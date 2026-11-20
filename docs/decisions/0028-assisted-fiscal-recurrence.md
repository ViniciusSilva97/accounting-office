# ADR 0028 — Recorrência assistida com confirmação e recibos

Data: 19/11/2026. Estado: aceito para homologação local. Rastreamento: #193/#181.
Evolui os [ADRs 0026](0026-fiscal-template-catalog.md) e [0027](0027-fiscal-model-selection.md).

## Decisão e limite de autorização

Entregar primeiro o controle mensal assistido: configuração por cliente, responsável, família
de modelo/padrão, próxima competência e versão de controle. Administrador ativo confere e confirma
cada execução. Modo Assisted é persistido, imutável na aplicação e limitado por check no banco.
Ativação assistida não significa consentimento para geração em background. O agendamento e a
identidade/auditoria de sistema serão decididos em outra fatia; não atribuir ações automáticas
a um funcionário como se ele tivesse confirmado uma operação.

## Estado e confirmação

Configuração tem Paused, Active e NeedsReview. Próxima competência é DateOnly mensal, sem
conversão UTC; o mês sugerido usa o fuso do escritório. Datas de autoria são UTC, apresentadas
no fuso da entidade. Mudar o cursor manualmente exige motivo e auditoria, sem inventar recibos
para meses intermediários.

Âncora imutável de catálogo identifica a família aprovada; cada mês recebe nova prévia da revisão
vigente, confirmada pelos IDs da #191. O padrão também é conferido novamente. Responsável ativo
com carteira é revalidado. Novas rotinas recebem responsável, sem presumir prazo estatutário;
rotinas existentes preservam planejamento, revisão, evidências e progresso.

Recibo imutável guarda autor humano, responsável, versão de controle, mês e resultado. Criado
ou existente avança um mês; bloqueado registra motivo e exige revisão sem avanço. Versão de
controle muda junto de configuração, pausa e execução, evitando sobrescrita por aba antiga.
Repetir versão/mês com recibo concluído retorna o mesmo resultado após autorização atual.

## Atomicidade e dependências

Compartilhar o contexto e a transação entre FiscalRecurrenceService e FiscalRoutineService,
registrando o concreto fiscal e a interface como a mesma instância scoped. Operações internas
de recorrência exigem transação do chamador; não abrir transações aninhadas.

Ordem comum: lock fiscal-recurrence por cliente, FiscalRoutineLock existente por competência,
depois conteúdo fiscal-template/fiscal-checklist. Abertura comum não adquire lock de recorrência;
publicadores só adquirem conteúdo. Não inverter essas dependências.

Rotina, planejamento, recibo, cursor e auditoria são gravados na mesma transação. Erro técnico
reverte tudo; tentativa posterior usa novo escopo. Bloqueios de negócio são gravados sem criar
rotina. Índice único recorrência/versão garante um recibo por confirmação. FK composta valida
escritório/cliente tanto da configuração quanto da rotina ligada ao recibo.

Migration aditiva 20261119000100_AddFiscalRecurrences preserva dados anteriores e recusa Down
depois de configurada. Proteções nos dois SaveChanges preservam recibos/configuração/mode.
Sem worker, nova dependência, fila externa ou alteração dos comandos Docker nesta entrega.

Operação e verificação: [recorrência assistida](../fiscal-recurrence.md). A #181 permanece aberta
para automação, calendário/dependências, indicadores e homologação dirigida.
