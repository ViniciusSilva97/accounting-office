# Chat ao vivo, sons e instalação

## Para usar

Após atualizar a imagem e entrar novamente, a barra inferior informa **Conectado · atualização
automática**. Em Atendimento, as conversas existentes recebem respostas sem F5, normalmente em
até três segundos, mais o tempo da rede. A gravação continua no PostgreSQL; a confirmação
**Mensagem salva** não significa que o destinatário leu. Rascunhos ficam apenas na memória da
página e são preservados durante atualizações, inclusive quando a equipe encerra a conversa.
Fechar/recarregar a página descarta o rascunho.

Em **Som e aplicativo**, marque **Avisos sonoros neste dispositivo**, escolha um dos três toques
enviados pelo responsável e ajuste o volume. **Ouvir toque** testa o áudio. A preferência é por
conta e navegador; o padrão é silencioso. Mensagens antigas não disparam som ao entrar/reconectar.
Abas da mesma conta coordenam avisos, com intervalo mínimo de cinco segundos. Alguns navegadores
exigem nova interação ao reabrir a página; a interface informa quando o áudio foi bloqueado.

- Desktop Chrome/Edge: abra o menu do navegador ou **Instalar aplicativo**, quando disponível.
- Android: menu do navegador → **Instalar aplicativo** ou **Adicionar à tela inicial**.
- iPhone/iPad: Safari → **Compartilhar** → **Adicionar à Tela de Início**.

Instalação depende de suporte do navegador e de HTTPS (localhost é exceção de desenvolvimento).
Um endereço HTTP com IP da rede local no celular não equivale a localhost. Instalar não elimina
login/MFA. Sem rede, uma tela neutra informa a indisponibilidade; nenhum documento ou conversa é
armazenado para consulta offline. O nome instalado é **EmpreendeConecta**.

## Notificações com o aplicativo fechado

Disponíveis somente depois de configurar Web Push no servidor. No dispositivo, use **Ativar
notificações com o app fechado** e conceda a permissão. No iOS, use o aplicativo adicionado à tela
inicial em uma versão compatível. O sistema operacional decide a entrega e o som: os três toques
personalizados são exclusivos da página aberta.

O alerta é genérico e abre a entrada do sistema, que repete a autorização. Nunca mostra mensagem,
nome de cliente ou documento na tela bloqueada. Cada inscrição dura 30 dias; o botão de ativação
também renova. **Desativar notificações externas** remove a inscrição deste navegador. **Sair**
encerra as sessões da conta e remove suas inscrições de todos os dispositivos. Avisos genéricos já
aceitos pelo serviço externo podem ainda aparecer por até um minuto.

Nesta entrega, os alertas internos seguem as notificações persistentes já existentes. No portal,
o alerta sonoro/push acompanha atividades do escritório em atendimentos. O contador do portal é
de pendências (solicitações/conversas aguardando cliente), não um recibo individual de leitura.
Alertas específicos de entrega de documento continuam pendentes. O contador separado de mensagens não lidas do portal é individual por conta; a leitura exige confirmação explícita na conversa.

## Operação e arquitetura

- Hub SignalR autenticado em `/api/live/hub`; estado autorizado em `/api/live/state`.
- O servidor compara um hash do estado persistido a cada três segundos por conexão e só envia
  alterações. O navegador refaz uma leitura autorizada do HTML. A recuperação é por snapshot
  completo; não depende de receber todos os eventos transitórios. Não há presença/digitação.
- Cada amostra abre um escopo EF novo e revalida security stamp, membro/contato e acesso ao cliente.
  Não existem grupos arbitrários fornecidos pelo navegador. Expiração ou revogação encerra o fluxo.
- Respostas AJAX usam `/api/live/message`, antiforgery e uma chave por tentativa lógica. Recibo e
  mensagem são gravados na mesma transação; trava PostgreSQL serializa reenvios da mesma chave.
  Repetir a chave com outro conteúdo é rejeitado. Não há reenvio automático em rede incerta.
- SignalR JS 10.0.0 distribuído localmente, com licença MIT em `wwwroot/vendor`.
- O service worker não cria cache. Atualizações não recarregam o formulário automaticamente.
- Web Push usa biblioteca WebPush 1.0.13. Endpoint/chaves de assinatura e security stamp ficam
  protegidos com Data Protection. Somente hashes de endpoint ficam em texto simples. Os dados
  trafegam pelos provedores de push do navegador, sem texto de negócio no payload.
- O cursor durável por inscrição agrega mudanças em um aviso; não é uma outbox por evento. O worker
  reivindica uma inscrição a cada dois segundos, usa `FOR UPDATE SKIP LOCKED`, timeout de dez
  segundos e reconsulta após trinta segundos. Revalida autorização antes do envio. 404/410 removem
  a inscrição; outras falhas têm até cinco tentativas com atraso exponencial. Tag fixa evita pilhas
  de alertas; não há garantia de entrega nem promessa de exatamente uma entrega pelo provedor.
- Múltiplas instâncias observam o mesmo PostgreSQL; não é necessário backplane para esta estratégia
  de snapshots. Compartilhar Data Protection e VAPID entre instâncias. Avaliar custo das consultas,
  conexões simultâneas, rate limiting, métricas e outbox de eventos antes de escalar o piloto.

## Configuração do servidor

Web Push é desativado por padrão. Gere um par VAPID uma única vez em shell administrativo:

```sh
dotnet AccountingOffice.Api.dll generate-vapid-keys
```

No Compose, execute `docker compose exec web dotnet AccountingOffice.Api.dll generate-vapid-keys`.
Guarde a saída como segredo, sem commit ou captura pública. Configure no ambiente do contêiner:

```text
WebPush__Enabled=true
WebPush__PublicKey=<chave pública gerada>
WebPush__PrivateKey=<chave privada gerada>
WebPush__Subject=mailto:<endereço administrativo real>
```

No Compose, preencha os equivalentes `WEB_PUSH_ENABLED`, `WEB_PUSH_PUBLIC_KEY`,
`WEB_PUSH_PRIVATE_KEY` e `WEB_PUSH_SUBJECT` no `.env` local (não versionado); recrie o serviço
com `docker compose up -d --build web`. `REALTIME_PUBLIC_ORIGIN` configura a origem do proxy.
Chat, sons e instalação não dependem de habilitar Web Push.

Persistir `DataProtection:KeysPath` no volume já usado pela aplicação. Não trocar VAPID sem
planejar nova inscrição dos dispositivos. Permitir saída HTTPS para FCM, Mozilla, Apple e Windows
Push; os endpoints aceitos são explicitamente limitados e redirecionamentos HTTP são recusados.

O proxy deve encaminhar WebSocket e manter conexões; SignalR também negocia os transportes
alternativos. Se TLS terminar no proxy, configurar `Realtime__PublicOrigin` com a origem pública
exata (por exemplo `https://app.exemplo.com`, sem barra final). Cookies Secure e encaminhamento
confiável do esquema devem ser configurados no deploy HTTPS antes do piloto.

A migração `202611050001_AddBrowserPush` cria inscrições e recibos de envio. Backups precisam
preservar as chaves Data Protection separadamente. Recibos sem texto são mantidos para impedir
reenvios duplicados; definir retenção operacional antes do piloto.

## Validação deste incremento

A suíte inclui leitura autenticada, origem estrangeira, antiforgery, duplicação/conflito de envio,
isolamento de cliente, mudança de estado, proteção das inscrições e revalidação de acesso. Um
WebSocket real no TestServer acompanha a revogação de uma conexão aberta. O transporte de push
nos testes é simulado; isso não equivale a homologação com o provedor ou dispositivo físico.

Homologação dirigida: duas sessões (cliente/escritório), enviar e responder sem F5; digitar enquanto
chega outra resposta; simular queda/reconexão; ouvir os três toques e conferir volume/silêncio;
instalar no navegador escolhido. Para Web Push, configurar HTTPS/VAPID, ativar no dispositivo e
receber um alerta externo, depois revogar e confirmar o bloqueio. Registrar navegador/versão e
resultado observado. Não é necessário repetir toda a homologação da v0.2.
