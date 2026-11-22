# ADR 0030 — Automação mensal com autorização operacional e executor próprio

Data: 22/11/2026 (America/Sao_Paulo). Estado: aceita para #198, dentro da #195.

## Contexto e decisão

Assisted/ADR0028 exige confirmação humana. monthly-preparation-v1/ADR0029 registra
somente preparação e não é executável. A autorização monthly-generation-v1 é uma nova
decisão explícita, com calendário/limites apresentados antes de confirmar. Não converte
registros anteriores nem ativa automaticamente a instalação.

Dia 1–28, hora/minuto e fuso do escritório, primeira competência e revisão exata aprovados.
Uma competência por política/ciclo; no máximo dois meses anteriores ao atual. Backlog maior
exige revisão, sem geração parcial. DST gap usa primeiro minuto válido; fold usa primeira
ocorrência UTC. Datas são internas, não regras legais. Sem revisão futura aprovada por inferência.

Worker opt-in false, consulta de 60s/lote20 por padrão. Autorização e diagnóstico por cliente
independentes do gate global. Tentativa imutável e estado Processing/lease persistidos antes
de gerar. Lease 2min, timeout1min, três tentativas com esperas1/5min. Reinício/cancelamento
recupera lease e consome tentativa; exaustão exige reautorização administrativa. Escalonamento
é revisão visível na tela nesta entrega, sem nova notificação externa.

Executor fixo fiscal-monthly-v1 em recibos tipados de sistema. Autorizador e responsável
são referências humanas separadas; nunca executar o serviço assistido com ID de funcionário.
Reutilizar criação de snapshot/planejamento e confirmação do modelo sob FiscalRoutineLock,
sem fabricar AuditEvent humano para criação automática. Histórico combina auditoria humana
existente e resultados de sistema, mantendo autorização de carteira e limite de100 entradas.

Política operacional fixa a preparação e o controle inicial. Avanço automático atualiza
cursor e controle esperado juntos; alterações assistidas, pausa/revogação/reautorização,
elegibilidade, fuso, revisão e limites são revalidados sob a trava da recorrência. Autorização
nova é necessária para retomar bloqueio/exaustão. Existentes não são replanejadas.

Claim, execução e registro de falha usam contextos novos. Ordem: recorrência → competência
→ conteúdo. Rotina, planejamento, recibo e cursor atômicos. Resposta perdida depois de commit
é reconhecida pelo recibo, sem sobrescrever sucesso. Quando a falha não pode ser registrada,
o lease continua sendo evidência durável da tentativa. Concorrência entre processadores é
serializada no PostgreSQL; não amplia limites de vídeo em múltiplas réplicas.

Migration aditiva com FKs compostas, recibos/tentativas/autorizações imutáveis e Down recusado
após uso. Cursor preserva Mode=Assisted; LastChangeWasAutomatic evita atribuir avanço ao
último humano de UpdatedById. Três trilhas, testes de falha/concorrência/fuso e CI obrigatórios.
Não conclui conferência fiscal, não transmite obrigações, não fecha homologação ou v0.3.
