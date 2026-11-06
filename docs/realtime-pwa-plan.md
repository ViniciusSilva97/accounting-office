# Plano de comunicação em tempo real e aplicativo instalável

**Data:** 4 de novembro de 2026
**Estado:** implementação inicial nas issues #85–#88; detalhes em [guia do incremento](live-chat-installation.md).

A primeira entrega usa snapshots autorizados a cada três segundos e cursor persistente de push,
em vez de barramento/outbox por evento. A recuperação por snapshot substitui o cursor de mensagens
na interface. Recibos transacionais protegem o reenvio AJAX. Presença, leitura individual do portal,
alertas de documentos e validação de carga ficam para a evolução seguinte.

## Base e limites

PR #84 integrada em `c9e35a51e6dbb8d68e11e3767476d30d36e74053`.
O aceite manual da v0.2 está em [homologação](validation-v0.2.md).
Este plano evolui a ADR 0015 após validação do atendimento assíncrono; não transforma aceite
funcional em liberação de produção. Mantém .NET, Razor Pages, PostgreSQL e histórico persistido.

## Etapas e testes

1. **#85 — SignalR e notificações:** aviso versionado após commit, atualização dos contadores
   existentes, recuperação do estado persistido na reconexão e deduplicação. Começar pela equipe;
   ampliar para o portal após definir destinatários e leitura individual persistente.
2. **#86 — chat ao vivo:** reutilizar os handlers de mensagens, com confirmação de gravação,
   ordenação, cursor, idempotência e recuperação de lacunas. Presença/digitação são efêmeras;
   confirmação técnica de entrega não equivale à leitura. Fila e transferência são outra fatia.
3. **#87 — PWA:** manifest, ícones, responsividade, instalação por suporte detectado, atualização
   controlada e tela offline neutra. Cache permitido somente para assets públicos versionados;
   nunca HTML autenticado, APIs, documentos, tokens ou QR Codes. Instalação não dispensa login.
4. **#88 — Web Push:** assinatura por identidade/dispositivo, opt-in explícito, preferências,
   outbox, retentativas limitadas e remoção de endpoints expirados. Mensagens genéricas e clique
   com nova autorização. Logout/troca de conta desassocia push; revogação é revalidada no envio.

Cada etapa terá testes de duas empresas e dois escritórios, sessão expirada, desativação e
revogação durante conexão já aberta, além dos casos específicos. Mensagens de negócio são
persistidas antes dos eventos; canais transitórios não podem perder o histórico nem substituir
notificações não lidas. Avaliar contrapressão e limites de taxa antes do piloto.

## Infraestrutura

Começar no monólito. Documentar limites de conexões e proxy/WebSocket no deploy. Se houver
múltiplas instâncias, definir backplane/serviço gerenciado antes de prometer entrega entre nós.
Não introduzir Redis como dependência apenas para declarar suporte futuro.

Manter segredos VAPID em configuração protegida/cofre, sem versioná-los. Tratar endpoints de push
como dados sensíveis. Navegadores usam serviços externos de push; registrar o fluxo de dados e
avaliar o fornecedor antes do piloto. Serviço de push não recebe documentos ou texto de conversa.

## Matriz de homologação futura

- Chrome/Edge desktop, Chrome Android e Safari/iOS: registrar versões realmente testadas;
- instalação, atualização sem perder formulário, login/logout e comportamento offline;
- permissão aceita/recusada, aplicativo fechado quando suportado, assinatura expirada;
- troca de conta/dispositivo compartilhado, links sem autorização e revogação de acesso;
- queda/reconexão, eventos repetidos, recuperação do estado e múltiplas abas.

Revalidar compatibilidade na implementação. iOS/iPadOS têm requisitos específicos de instalação
na tela inicial e versão para Web Push; não prometer suporte universal nem entrega garantida.

## Referências técnicas

- [ASP.NET Core SignalR](https://learn.microsoft.com/aspnet/core/signalr/)
- [Instalação de PWAs — MDN](https://developer.mozilla.org/en-US/docs/Web/Progressive_web_apps/Guides/Making_PWAs_installable)
- [Web Push — Microsoft Edge](https://learn.microsoft.com/en-us/microsoft-edge/progressive-web-apps/how-to/push)
- [Web Push — Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)

