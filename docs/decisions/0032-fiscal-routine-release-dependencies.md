# ADR0032 — Dependências explícitas para liberação fiscal

- Estado: aceito para implementação incremental.
- Data: 22/11/2026.
- Acompanhamento: #202, dentro da #181.

## Contexto

O fluxo V1 tem três etapas ordenadas e regras de pendências, evidências e revisor. O calendário
manual de obrigações é independente. Precisamos de um primeiro pré-requisito operacional sem
reescrever snapshots existentes nem introduzir um motor de fluxo genérico.

## Decisão

Permitir que uma rotina já iniciada exija a liberação de competências estritamente anteriores
do mesmo cliente/escritório antes da sua liberação final. Cadastro e cancelamento são manuais,
justificados e auditados atomicamente. Um nonce protege repetição; o vínculo ativo é único e
cancelamento preserva o registro. Rotinas liberadas congelam os vínculos. Até 20 ativos por rotina,
leitura paginada de 50 com contador global de bloqueios.

Todos os escritores relevantes serializam pela FiscalRoutineLock atual. Cadastro toma antes a
trava própria do nonce, sem inverter contratos de recorrência/conteúdo. Autorização e estado são
reconsultados após espera. O pré-requisito não pode reabrir no fluxo atual, portanto não exige
trava adicional. Se futuramente houver reabertura, será obrigatório definir invalidação e locks
antes de disponibilizá-la. A ordem estrita de competências impede ciclos.

## Consequências

Não há alteração de WorkflowVersion/TotalSteps/StepOrder nem vínculos implícitos em geração
mensal. Sem mudança de comandos Docker, regras legais, apuração própria ou event sourcing.
Migração aditiva e reversão após uso recusada preservam auditoria. Dependências entre serviços,
obrigações/etapas, SLA e indicadores continuam com escopo próprio.

Guia: [dependências fiscais](../fiscal-routine-dependencies.md).
