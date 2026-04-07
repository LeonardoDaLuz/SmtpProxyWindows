using System.Net;
using System.Net.Sockets;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

public class SmtpProxyWorker(ILogger<SmtpProxyWorker> logger) : BackgroundService
{
    const int ListenPort = 2525;
    const string GmailHost = "smtp.gmail.com";
    const int GmailPort = 587;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var listener = new TcpListener(IPAddress.Loopback, ListenPort);
        listener.Start();
        logger.LogInformation("SMTP Proxy listening on port {Port}", ListenPort);

        while (!stoppingToken.IsCancellationRequested)
        {
            var client = await listener.AcceptTcpClientAsync(stoppingToken);
            _ = Task.Run(() => HandleClient(client, stoppingToken), stoppingToken);
        }

        listener.Stop();
    }

    async Task HandleClient(TcpClient tcpClient, CancellationToken ct)
    {
        using var client = tcpClient;
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true) { AutoFlush = true };

        string? user = null;
        string? pass = null;
        string? mailFrom = null;
        var rcptTo = new List<string>();

        await writer.WriteLineAsync("220 smtp-proxy ESMTP ready");

        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            var cmd = line.Split(' ')[0].ToUpperInvariant();

            if (cmd == "EHLO" || cmd == "HELO")
            {
                await writer.WriteLineAsync("250-smtp-proxy\r\n250-AUTH LOGIN PLAIN\r\n250 OK");
            }
            else if (cmd == "AUTH")
            {
                var parts = line.Split(' ');

                if (parts.Length >= 2 && parts[1].ToUpperInvariant() == "PLAIN")
                {
                    string encoded = parts.Length >= 3 ? parts[2] : "";
                    if (string.IsNullOrEmpty(encoded))
                    {
                        await writer.WriteLineAsync("334 ");
                        encoded = await reader.ReadLineAsync(ct) ?? "";
                    }
                    var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
                    var authParts = decoded.Split('\0');
                    user = authParts.Length >= 2 ? authParts[^2] : null;
                    pass = authParts.Length >= 1 ? authParts[^1] : null;
                }
                else // AUTH LOGIN
                {
                    await writer.WriteLineAsync("334 " + Convert.ToBase64String(Encoding.ASCII.GetBytes("Username:")));
                    var userLine = await reader.ReadLineAsync(ct) ?? "";
                    user = Encoding.UTF8.GetString(Convert.FromBase64String(userLine));

                    await writer.WriteLineAsync("334 " + Convert.ToBase64String(Encoding.ASCII.GetBytes("Password:")));
                    var passLine = await reader.ReadLineAsync(ct) ?? "";
                    pass = Encoding.UTF8.GetString(Convert.FromBase64String(passLine));
                }

                await writer.WriteLineAsync("235 Authentication successful");
            }
            else if (cmd == "MAIL")
            {
                mailFrom = ExtractAddress(line);
                await writer.WriteLineAsync("250 OK");
            }
            else if (cmd == "RCPT")
            {
                rcptTo.Add(ExtractAddress(line));
                await writer.WriteLineAsync("250 OK");
            }
            else if (cmd == "DATA")
            {
                await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                var dataLines = new List<string>();
                while ((line = await reader.ReadLineAsync(ct)) != null && line != ".")
                    dataLines.Add(line);

                try
                {
                    await ForwardToGmail(user!, pass!, mailFrom!, rcptTo, dataLines);
                    logger.LogInformation("Message from {From} forwarded to {To}", mailFrom, string.Join(", ", rcptTo));
                    await writer.WriteLineAsync("250 OK: message forwarded");
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to forward message from {From}", mailFrom);
                    await writer.WriteLineAsync($"554 Error: {ex.Message}");
                }

                mailFrom = null;
                rcptTo = new List<string>();
            }
            else if (cmd == "RSET")
            {
                mailFrom = null;
                rcptTo = new List<string>();
                await writer.WriteLineAsync("250 OK");
            }
            else if (cmd == "NOOP")
            {
                await writer.WriteLineAsync("250 OK");
            }
            else if (cmd == "QUIT")
            {
                await writer.WriteLineAsync("221 Bye");
                break;
            }
            else
            {
                await writer.WriteLineAsync("502 Command not implemented");
            }
        }
    }

    static async Task ForwardToGmail(string user, string pass, string mailFrom, List<string> rcptTo, List<string> dataLines)
    {
        var rawMessage = string.Join("\r\n", dataLines);
        var message = MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(rawMessage)));

        if (message.From.Count == 0)
            message.From.Add(MailboxAddress.Parse(mailFrom));
        if (message.To.Count == 0)
            foreach (var rcpt in rcptTo)
                message.To.Add(MailboxAddress.Parse(rcpt));

        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(GmailHost, GmailPort, SecureSocketOptions.StartTls);
        await smtp.AuthenticateAsync(user, pass);
        await smtp.SendAsync(message);
        await smtp.DisconnectAsync(true);
    }

    static string ExtractAddress(string line)
    {
        var start = line.IndexOf('<');
        var end = line.IndexOf('>');
        if (start >= 0 && end > start)
            return line[(start + 1)..end];
        return line.Split(' ').Last();
    }
}
