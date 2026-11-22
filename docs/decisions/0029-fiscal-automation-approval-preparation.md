# ADR 0029 — Preparação explícita da autorização automática fiscal

Data: 21/11/2026 (America/Sao_Paulo). Estado: aceita para a primeira fatia #196 da #195.

## Contexto

O modo Assisted (#193/ADR 0028) exige confirmação humana e não autoriza um worker.
A #195 acrescentará automação com calendário, limites, recuperação e identidade próprios.
Antes da execução, a revisão administrativa precisa ser explícita e rastreável, sem
alterar a semântica dos recibos humanos existentes ou ampliar silenciosamente o acesso.

## Decisão

Entregar primeiro uma preparação administrativa consultável: prévia sem escrita,
aprovação expressa com motivo, revogação e histórico imutável. A política versionada
`monthly-preparation-v1` **não é executável**. Um processador futuro não poderá usar
essa decisão ou MatchesCurrentConfiguration como capacidade de execução por si só;
precisará de autorização operacional específica após apresentar calendário/limites.

Cada decisão possui sequência por recorrência e snapshot da versão de controle,
competência inicial, responsável, revisão exata de catálogo/padrão e fuso. A revogação
conserva o snapshot aprovado. Alteração/avanço assistido torna a aprovação desatualizada;
comparação e elegibilidade são calculadas na consulta, sem escrita oculta em GET.

Autoria é humana nesta etapa: ActorId administrativo real no registro e no AuditEvent.
Responsável indica atribuição planejada, nunca autor da execução. O executor futuro
terá identidade de sistema e recibo/auditoria próprios; não poderá chamar ExecuteAsync
com o ID do aprovador/responsável como se alguém tivesse clicado. Esses contratos ainda
não são implementados ou declarados concluídos por esta fatia.

Escritas serializadas pela mesma trava da recorrência assistida. Aprovar revalida o
modelo sob FiscalRoutineLock e conteúdo; decisão e auditoria são atômicas. Chaves
compostas no banco protegem escopo. Decisões são acrescentáveis nos dois SaveChanges;
Down após uso é recusado. Não reescrever recibos/competências ou trocar Mode=Assisted.

## Consequências

Há um passo visível de preparação, com aviso expresso de que a automação ainda está
indisponível. Isso permite testar o contrato administrativo antes de adicionar efeitos
em background. Reaprovação não agenda trabalho e não conclui a #195 ou a v0.3.

Na continuação, definir autorização operacional, primeiro mês, dia/horário/fuso,
revisões futuras aprovadas, limite de backlog, estado durável de tentativas, pausas,
identidade de sistema e recuperação após commit. Testar duas instâncias e reinícios
antes de disponibilizar o processador. Não inferir essas decisões desta preparação.
