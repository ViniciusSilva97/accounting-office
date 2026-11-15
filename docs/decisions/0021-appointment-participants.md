# 0021 — Participantes convidados e admissão individual

Status: aceito para a etapa de chat/documentos com convidados. Evolui a proposta 0020;
o vídeo da ADR 0019 continua restrito às duas pessoas principais.

Persistir convites tipados em AppointmentParticipant, separados de RequestedById e AssigneeId.
Só o responsável confirmado cria, admite ou revoga; o convidado aceita com sua própria
identidade. Limite inicial: dois convites ativos, serializados pela trava do agendamento
compartilhada com confirmação, admissão, encerramento e envio de mensagens.

Convite não altera carteira, acesso ao portal ou permissões de documentos. IAppointmentRoomAccess
passa a aceitar convidados admitidos, conservando sessão, empresa, participantes principais,
estado e janela. O contexto explicita CanUseVideo e CanManageParticipants; a autorização de
vídeo recusa convidados mesmo se tentarem acessar o hub sem usar a interface. Revogar ou
encerrar invalida envios/downloads e revalida a sala pelo mecanismo periódico existente.

A identificação e os marcos já gravados são imutáveis pelo EF; o banco garante tipo de ator,
escopo relacional e unicidade de convite ativo por participante. Auditoria tipada conserva
eventos separados de convite/aceite/admissão/revogação, com metadados do participante.
Admissão individual e inscrição no vídeo serão coordenadas na entrega futura de grupo.

A migration é aditiva e não altera agendamentos ou conversas. Reverter a migration remove os
convites novos; backups operacionais devem preceder qualquer rollback destrutivo de schema.
Guia: ../appointment-participants.md.
