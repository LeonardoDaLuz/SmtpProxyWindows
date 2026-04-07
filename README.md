# SMTP Proxy

Proxy SMTP local que aceita conexões sem TLS e repassa para o Gmail com STARTTLS, resolvendo o erro:

> "Must issue a STARTTLS command first"

## Como funciona

```
App Legada --plaintext--> localhost:2525 --STARTTLS--> smtp.gmail.com:587
```

## Instalando como serviço no Windows

### 1. Publicar o executável

Em um terminal (PowerShell ou CMD), na pasta do projeto:

```powershell
dotnet publish -c Release -r win-x64 --self-contained -o C:\SmtpProxy
```

Isso gera um `.exe` standalone em `C:\SmtpProxy` — sem precisar do .NET instalado na máquina.

### 2. Criar o serviço

Abra o **PowerShell como Administrador** e execute:

```powershell
sc.exe create SmtpProxy binPath="C:\SmtpProxy\SmtpProxy.exe" start=auto DisplayName="SMTP Proxy"
sc.exe description SmtpProxy "Proxy SMTP local para Gmail com STARTTLS"
sc.exe start SmtpProxy
```

O serviço inicia automaticamente com o Windows.

### 3. Verificar se está rodando

```powershell
sc.exe query SmtpProxy
```

### Comandos úteis

```powershell
# Parar o serviço
sc.exe stop SmtpProxy

# Reiniciar
sc.exe stop SmtpProxy; sc.exe start SmtpProxy

# Remover o serviço
sc.exe stop SmtpProxy
sc.exe delete SmtpProxy
```

## Configuração da aplicação legada

| Campo    | Valor         |
|----------|---------------|
| Host     | `127.0.0.1`   |
| Porta    | `2525`        |
| TLS/SSL  | Desligado     |
| Usuário  | conta Gmail   |
| Senha    | senha de app  |

A senha de app do Gmail é gerada em: **Conta Google → Segurança → Senhas de app**.

## Logs

Os logs do serviço ficam no **Visualizador de Eventos do Windows**:

```
Visualizador de Eventos → Logs do Windows → Aplicativo
```

Filtrar pela origem: `SmtpProxy`.
