# 0019 — Chamada de duas pessoas com WebRTC

Status: aceito para implantação de uma instância, com ativação condicionada à homologação.

## Contexto

A agenda, a recepção e o gate da sala já existem. A chamada deve usar os mesmos participantes,
preservar o chat e os documentos e liberar dispositivos quando o atendimento termina. O escritório
atual precisa de contato e atendente, sem gravação nem contratação obrigatória de serviço externo.

## Decisão

Usar WebRTC no navegador e um hub SignalR dedicado apenas para sinalização. Mídia passa por TURN,
com credenciais REST temporárias emitidas pelo adaptador de infraestrutura. Não transportar áudio
ou vídeo pelo hub do chat nem persistir SDP/candidatos. Não embutir serviços públicos de terceiros.

As sessões revalidam identidade e participação na entrada, em cada sinal e heartbeat e pelo worker
do servidor. O gate continua em IAppointmentRoomAccess; a admissão não é autorização permanente.
Uma conexão por papel evita que uma aba adicional substitua silenciosamente uma chamada em uso.

Estado transitório fica em VideoRoomRegistry na instância. Esta implementação não suporta múltiplas
réplicas ou balanceamento entre instâncias. Antes de escalar, implementar coordenação distribuída
ou um adaptador de servidor de mídia e repetir os testes de isolamento/revogação. Não tratar um
backplane de notificações do chat como solução implícita para a mídia.

## Consequências

O vídeo permanece desligado até preparar HTTPS e TURN. Mudanças de conectividade exigem reentrada
explícita; captura não reinicia automaticamente. Chat e documentos continuam utilizáveis se a mídia
falhar. Negociação e captura são verificadas com simuladores, e hub/identidade com WebSocket real;
conectividade entre redes, dispositivos e tela exigem homologação real antes de ativar.

Referências: [WebRTC/W3C](https://www.w3.org/TR/webrtc/),
[TURN REST/coturn](https://github.com/coturn/coturn/wiki/turnserver),
[segurança SignalR](https://learn.microsoft.com/aspnet/core/signalr/security).
