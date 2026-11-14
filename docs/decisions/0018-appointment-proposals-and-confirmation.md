# ADR 0018 — proposta de horário vinculada ao atendimento

## Contexto

O escritório virtual precisa começar com compromissos rastreáveis antes de acrescentar
recepção e vídeo. O chat, as empresas e os contatos autorizados já existem. A disponibilidade
comercial da equipe ainda não possui regras configuradas.

## Decisão

O cliente propõe um atendimento de 30 minutos, futuro e dentro de 90 dias, vinculado à conversa
da própria empresa. O pedido permanece pendente e não reserva capacidade. Um membro ativo com
acesso de alteração confirma para si ou cancela; apenas o contato solicitante cancela pelo
portal. Remarcar significa cancelar e solicitar outro horário, preservando o registro anterior.

Horários são informados no fuso do escritório e persistidos em UTC. Datas locais ambíguas ou
inexistentes são rejeitadas. As consultas mostram até 100 compromissos, priorizando os próximos
ativos e incluindo registros desde sete dias atrás. Históricos anteriores permanecem no banco.

Os casos de uso ficam atrás de IAppointmentService em Application. Infrastructure aplica EF,
autorização vigente, transações e auditoria. A API obtém a identidade da sessão e adapta os
formulários; não recebe a empresa ou o ator como autoridade do corpo do pedido.

Cada mudança adquire primeiro o advisory lock appointment:{id}. A confirmação adquire depois
appointment-calendar:{memberId} e verifica todos os compromissos confirmados desse membro,
inclusive em outras empresas. Intervalos usam início inclusivo e fim exclusivo: um horário pode
começar quando o anterior termina. Cancelar usa apenas o lock do pedido. Esta ordem deve ser
preservada em futuros escritores; a garantia de capacidade depende de usarem esse contrato.
Não há nova extensão do PostgreSQL nem transporte de mídia nesta entrega.

Reenvios do mesmo pedido e confirmação são idempotentes; outro conteúdo com a mesma chave é
conflito. Pedido, conversa e horários são imutáveis após gravação; confirmação guarda responsável
e autoria. Cancelamento é lógico e não pode ser revertido. Auditoria acrescentável registra IDs,
estado, horários e tipo de ator, sem copiar assunto ou mensagem do chat para seus metadados.

## Consequências

- confirmação manual não promete disponibilidade nem expediente antes de a equipe aceitar;
- capacidade é uma confirmação por atendente e intervalo; não há reservas automáticas;
- duração, expediente, conclusão, ausência, reassociação e lembretes são incrementos próprios;
- confirmações e cancelamentos aparecem ao consultar a agenda; não há avisos automáticos novos;
- recepção, admissão, vídeo e painel integrado de documentos continuam na evolução da issue #153;
- Down remove os agendamentos, preservando conversas, documentos, auditoria e rotinas existentes;
- testes precisam exercer concorrência com contextos independentes e isolamento de participantes.


A autoria da agenda usa AppointmentActivity, histórico próprio acrescentável, com FKs distintas
para MemberId ou ContactId e exatamente um autor por evento. Não reutiliza audit_events para
atores do portal: essa tabela histórica é vinculada a team_members. Cada pedido tem no máximo
um evento de solicitação, confirmação e cancelamento, protegido contra edição e exclusão.



## Evolução da recepção (#156)

A reserva permanece Confirmed durante o atendimento. Os marcos de recepção são dados separados,
com autor e horários imutáveis. Chegada é permitida de StartsAt - 10 minutos até EndsAt; admissão
somente de StartsAt até EndsAt, após chegada. Somente o responsável confirmado admite e encerra.
Cancelamento antes do início fecha a espera, e encerramento registrado não pode ser revertido.

Todos os escritores continuam usando o lock do pedido. A leitura calcula expiração pelo relógio,
sem produzir eventos fictícios de ausência/conclusão. Encerrar depois da janela é permitido para
regularizar o histórico; não estende autorização de mídia. A futura sala verificará a janela e
as permissões no servidor, além da admissão. Atualização desta fase é por consulta explícita.
