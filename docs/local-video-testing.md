# Testar a chamada no próprio computador

O perfil local permite testar cliente e atendente em duas sessões separadas no mesmo computador,
sem domínio público, certificado ou servidor TURN. Use Chrome ou Edge atualizado, Docker Compose
2.24.4+ e o arquivo .env que você já usa no projeto. As permissões de câmera/microfone continuam
sendo solicitadas ao clicar em Entrar na chamada.

## Atualizar e iniciar

Execute na pasta do repositório, no PowerShell ou terminal habitual:

```bash
git switch main
git pull --ff-only
docker compose -f compose.yaml -f compose.video.local.yaml up -d --build
```

Abra **http://localhost:8080**. Se você configurou APP_PORT no .env, use esse número na URL.
Use exatamente localhost; o perfil limita o Host e publica a porta somente em 127.0.0.1.
O vídeo fica ativo neste overlay de desenvolvimento. O perfil base mantém sua configuração normal.
Não combine este overlay com compose.video.yaml, que é o perfil HTTPS/TURN para servidor.

Use o mesmo projeto Compose/diretório que já usa para preservar banco e volumes. Se você sempre
passa --project-name, continue passando o mesmo valor. Nenhum arquivo de dados é apagado por esses
comandos; não é necessário executar down -v. O .env precisa conter a chave Meilisearch e as demais
configurações já exigidas pelo ambiente padrão.

## Validar uma chamada

1. Entre como atendente numa janela normal e como cliente numa janela anônima ou outro navegador.
2. Pelo cliente, solicite um horário para alguns minutos à frente. Confirme pelo atendente.
3. Registre a chegada do cliente e, quando o horário começar, admita pelo atendente.
4. Clique Entrar na sala em cada sessão e depois Entrar na chamada. Autorize os dispositivos.
5. Confira imagem, microfone, silenciar/desligar e compartilhamento de tela quando disponível.
   Ao compartilhar a tela, escolha uma janela de teste para evitar exibir informações pessoais.
6. Envie mensagens e baixe documentos durante a chamada. O vídeo deve continuar conectado.
7. Saia da chamada e entre novamente. Depois encerre o atendimento pelo atendente e confira que
   as duas sessões deixam a chamada, liberam os dispositivos e não conseguem reabrir a sala.

Use fones para evitar retorno de áudio entre as duas sessões. Se o dispositivo permitir captura
em apenas um aplicativo, entre apenas com áudio em uma sessão ou teste primeiro o vídeo em uma
delas. Permissão negada ou dispositivo ocupado pode ser corrigido nas permissões do navegador.
Este modo não usa STUN/TURN externo e não exige instalar certificados nem desativar proteções
do navegador. A indicação Ambiente de teste local aparece na sala.

## Limites e retorno ao padrão

LocalTesting só é aceito em Development com origem canônica loopback (HTTP/HTTPS) ou IPv4
privado RFC 1918 com HTTPS. Produção e origens públicas são recusadas. O navegador reconhece localhost como contexto local
confiável para câmera/microfone; http://IP-DO-COMPUTADOR não é equivalente para este perfil.

O celular não acessa este perfil, pois localhost no celular é o próprio aparelho. Para testar
computador e celular, use um ambiente HTTPS na rede com certificado confiável e a configuração
de mídia adequada. Para preparar primeiro o acesso seguro na rede doméstica, veja [HTTPS local](local-https-testing.md).
Esse perfil habilita vídeo direto para teste entre aparelhos na mesma rede. A infraestrutura HTTPS/TURN continua documentada em
[homologação](video-homologation-profile.md); este teste não a substitui.

Para voltar ao ambiente padrão:

```bash
docker compose -f compose.yaml up -d --build
```

O perfil base volta a usar a configuração de vídeo do .env e sua publicação de porta habitual.
Sem ativação explícita no .env, o vídeo fica desligado. Não há migration nesta adaptação.

## Evidência automatizada

O CI verifica configuração local/loopback, rejeição em outros ambientes e manutenção do relay no
modo padrão. Um teste no Chrome usa o JavaScript de mídia da aplicação, APIs WebRTC reais e câmera/
microfone simulados para trocar áudio/vídeo entre sessões isoladas, sair, reentrar e liberar capturas.
A sinalização desse teste de navegador é um transporte determinístico de teste; identidade e hub
são exercitados separadamente pelos testes de integração com WebSocket real.

Isso confirma o fluxo automatizado, mas não substitui conferir seus dispositivos e permissões.
Referências: [contextos seguros](https://www.w3.org/TR/secure-contexts/) e
[testes WebRTC](https://webrtc.org/getting-started/testing).
