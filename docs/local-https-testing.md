# HTTPS na rede local (Windows e Android)

Este perfil publica o sistema em **https://192.168.3.4:8443** com uma autoridade
certificadora local do Caddy. Requer Docker Compose 2.24.4+, o arquivo .env habitual,
IP reservado no roteador e celular no mesmo Wi-Fi. Mantenha o mesmo diretório e nome
do projeto Compose para reutilizar banco e documentos. Não execute down -v.

O HTTPS permite testar login, chat e documentos com conexão confiável nos dois aparelhos.
Este perfil mantém o vídeo desligado: o perfil de vídeo localhost aceita apenas loopback
e o perfil público requer TURN. A configuração de mídia entre aparelhos será uma etapa
separada; instalar o certificado não ativa a chamada.

## Iniciar

Na pasta do projeto, no PowerShell:

```powershell
git switch main
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
docker compose -f compose.yaml -f compose.https.lan.yaml ps
```

Não combine este overlay com compose.video.local.yaml ou compose.video.yaml.
O serviço web deixa de publicar HTTP diretamente; o proxy publica apenas a porta 8443
no IP configurado. Não é necessário abrir portas no roteador para a Internet.

Se o computador usar outro IP, adicione LAN_HTTPS_HOST=IP-DO-COMPUTADOR ao .env antes
de iniciar. Use esse mesmo IP na URL. Se a sub-rede Docker 172.30.44.0/24 já estiver
ocupada, configure LAN_PROXY_SUBNET, LAN_PROXY_IP e LAN_WEB_IP com uma sub-rede livre e
dois endereços distintos dentro dela, diferentes do gateway. O proxy usa .2 e o web .3
por padrão; ambos têm IP fixo para impedir que a alocação automática ocupe o IP do proxy. A origem do chat e o proxy precisam permanecer iguais.

## Confiar no certificado no Windows

Depois que lan_https estiver em execução:

```powershell
docker compose -f compose.yaml -f compose.https.lan.yaml cp lan_https:/data/caddy/pki/authorities/local/root.crt ./accounting-local-ca.crt
Import-Certificate -FilePath .\accounting-local-ca.crt -CertStoreLocation Cert:\CurrentUser\Root
```

O segundo comando instala a confiança somente para seu usuário; confirme o diálogo
do Windows. Feche e reabra Chrome ou Edge. Abra https://192.168.3.4:8443 e confirme
que não há alerta de certificado. Teste também:

```powershell
curl.exe --fail https://192.168.3.4:8443/health/ready
```

Não use -k nem ignore o aviso do navegador. Exporte e instale somente root.crt.
As chaves privadas permanecem no volume do Caddy e não devem ser compartilhadas.
O certificado exportado é ignorado pelo Git.

## Confiar no certificado no Android

1. Transfira accounting-local-ca.crt ao celular por USB ou outro canal de sua confiança.
2. Nas Configurações do Android, pesquise por **Instalar certificado**.
3. Escolha **Certificado de CA** e selecione accounting-local-ca.crt.
   O caminho pode aparecer em Segurança e privacidade > Mais configurações >
   Criptografia e credenciais > Instalar um certificado. O nome varia por aparelho.
4. Confirme o aviso de instalação, feche e reabra Chrome.
5. No mesmo Wi-Fi, abra **https://192.168.3.4:8443**. Deve abrir sem alerta.

Essa autoridade é para seu ambiente de desenvolvimento. Instale somente nos aparelhos
que participarão do teste. Para removê-la depois, use as credenciais de usuário no Android;
no Windows, certmgr.msc > Autoridades de Certificação Raiz Confiáveis > Certificados.
Antes de excluir, confira a impressão digital com Get-PfxCertificate .\accounting-local-ca.crt.

## Atualizar uma instalação com erro Address already in use

Na versão inicial do perfil, o web podia receber automaticamente o IP reservado ao proxy.
A configuração corrigida fixa IPs distintos para os dois serviços. Para liberar os endpoints
antigos, execute na pasta habitual (interrompe os serviços brevemente e preserva volumes):

```powershell
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml down
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
```

Use down sem -v. Não é necessário alterar o IP Wi-Fi reservado no roteador.

## Se não conectar

Primeiro teste no próprio computador. Se ele funciona e o celular não, confirme mesmo Wi-Fi,
ausência de isolamento de clientes e permissão para a porta 8443 no Firewall do Windows.
Em uma rede doméstica configurada como Privada, um PowerShell como administrador permite:

```powershell
New-NetFirewallRule -DisplayName "Accounting Office HTTPS local" -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8443 -Profile Private -RemoteAddress LocalSubnet
```

Não desative o firewall. Para retirar a regra: Remove-NetFirewallRule -DisplayName
"Accounting Office HTTPS local". Se o Docker Desktop não conseguir publicar o IP específico,
confirme que 192.168.3.4 ainda pertence ao Wi-Fi e que a porta 8443 está livre.
Consulte os logs com docker compose -f compose.yaml -f compose.https.lan.yaml logs --tail 80 lan_https web.

Se o navegador avisar de certificado, confira a instalação como CA e o IP exato.
Os volumes lan_caddy_data e lan_caddy_config preservam a CA entre reinícios.
Se excluir o volume de dados do Caddy, precisará exportar e confiar na nova CA.

## Retornar ao acesso habitual

```powershell
docker compose -f compose.yaml -f compose.https.lan.yaml stop lan_https
docker compose -f compose.yaml up -d --build
```

O sistema volta à publicação HTTP habitual e à configuração de vídeo do .env.
Os dados existentes e a CA são preservados.

Referências: [HTTPS automático do Caddy](https://caddyserver.com/docs/automatic-https)
e [TLS interno](https://caddyserver.com/docs/caddyfile/directives/tls).
