# ADR0033 — Compromisso explícito para liberação fiscal

- Estado: aceito para implementação incremental.
- Data: 22/11/2026 (America/Sao_Paulo).
- Acompanhamento: #204, dentro da #181.

## Contexto

O planejamento diário DueDate e o calendário de obrigações já existem. Precisamos registrar
um compromisso operacional preciso e evidenciar seu cumprimento sem atribuir horários presumidos
às competências históricas ou substituir regras legais/processamento externo.

## Decisão

SLA opcional por rotina iniciada: data/hora informada no fuso do escritório com justificativa e
versão esperada. Precisão de minuto, limite exato inclusivo; persistência UTC e fuso de cada versão.
Fuso alterado após abrir formulário, horários inexistentes/ambíguos e edição desatualizada são
recusados. Ajuste, cancelamento e reativação antes de liberar mantêm histórico por versão.

A liberação final captura instante e ator na mesma transação do progresso e auditoria. O resultado
cumprido/descumprido compara esse instante com o compromisso congelado, sem depender de consultas
posteriores. Cancelado não recebe resultado. Sem SLA não se presume meta ou instante histórico.
FiscalRoutineLock e o DbContext scoped existentes serializam configuração, cancelamento e liberação;
autorização e estado são revalidados após a espera. Nenhum novo lock ou worker é introduzido.

## Consequências

SLA não gera prazo legal, dias úteis, pausa por pendência, alteração de DueDate ou vínculos na
recorrência. Não muda a V1, modelos ou gates de liberação existentes. Indicadores e notificações
exigem escopo próprio. Auditoria tipada Before/After/Reason e índice por versão preservam o caminho
das decisões; resultado e histórico salvos são protegidos nos dois SaveChanges. Migração aditiva
sem backfill e Down após uso recusado. Comandos Docker iguais, sem event sourcing.

Guia: [SLA fiscal](../fiscal-routine-sla.md).

## Validação local — 25/11/2026

A integração funcional usa build/publicação Release, suíte completa/cobertura/guard async e
recuperação dirigida nativa com PostgreSQL/arquivos reais, incluindo SLA e auditoria persistidos.
O mesmo teste continua disponível no harness Docker manual. Não há mudança de imagem, Compose
ou armazenamento. Construção da imagem e homologação de containers não executadas permanecem
como aceites operacionais, sem tratar a evidência nativa como aprovação de Docker/produção.
