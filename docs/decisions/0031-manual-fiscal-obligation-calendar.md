# ADR0031 — Calendário manual de obrigações com histórico de versões

Data: 22/11/2026 (America/Sao_Paulo). Estado: aceita para #200, primeira fatia de calendário da #181.

## Contexto

A rotina fiscal possui prazo interno único por competência e checklist de três etapas;
a automação mensal cria/conserva essas rotinas. O escritório precisa acompanhar múltiplas
obrigações com vencimentos próprios, sem inferir regras legais ou substituir o fluxo existente.

## Decisão

Entregar primeiro o registro manual por cliente e competência, com título, vencimento,
responsável opcional e referência textual. Competência e vencimento são conceitos distintos;
o calendário filtra por mês do vencimento, situação e responsabilidade, com autorização SQL
e paginação. Datas não carregam horário; atraso usa o dia local do escritório.

Estados Pending/Completed/Cancelled. Alterações de planejamento e transições exigem motivo;
reabrir antes de editar um estado encerrado ou passar entre conclusão/cancelamento. A conclusão
é uma declaração da equipe, sem comprovação automática de transmissão. Não inferir obrigação,
feriado, vencimento legal, cobrança de SLA ou dependência do checklist nesta entrega.

Nonce por cadastro, versão otimista e advisory lock por obrigação serializam escritores.
Autorização revalidada depois da espera; escrita e auditoria humana atômicas. FKs compostas
protegem escopo, competência/autoria inicial são imutáveis e exclusão é substituída por cancelamento.
AuditEvent existente guarda Before/After/Reason tipados, sem criar um motor de Event Sourcing.
Índice parcial por objeto/versão garante unicidade e ordenação lógica independente do relógio.
Até20 alterações exibidas; histórico persistido não é truncado. Registros antigos de outros
módulos não são reescritos ou submetidos ao novo índice parcial.

Novo/editar exige cliente ativo/onboarding e responsável elegível. Transições de acompanhamento
continuam autorizadas pela carteira para tratar registros de clientes inativos. Consulta é somente
leitura; portal/empresa estrangeira não acessam. Referência permanece texto, sem fetch ou link executável.

## Consequências

Calendário utilizável antes de introduzir regras variáveis. Não gera obrigações em massa e não
modifica a rotina/automação ou seus locks. Dependências e SLA precisam de contratos versionados
e PRs próprios. Migration aditiva com Down após uso recusado; backup inclui registros/auditoria.
Testes de concorrência, relógio, escopo, falha de auditoria e atualização obrigatórios.
Docker permanece igual. A #181 continua aberta para homologação e próximas entregas.
