# ADR 0027 — Origem fiscal fixada na competência

Data: 18/11/2026. Estado: aceito para homologação local. Rastreamento: #191/#181.
Evolui o [ADR 0026](0026-fiscal-template-catalog.md).

## Decisão

Permitir seleção explícita do padrão ou de uma família do catálogo na prévia individual/em lote.
Resolver a revisão por escritório e competência e enviar os IDs conferidos à confirmação;
nunca substituir silenciosamente a seleção pela última revisão ao gravar.

Para o catálogo, o início de vigência é mensal e crescente por família. A consulta usa a última
revisão iniciada até a competência. Para o padrão, usa a revisão atual na prévia. Analistas e
contadores autorizados ao cliente podem escolher, sem ampliar a publicação administrativa.
Pesquisa de modelos é limitada a 50 resultados mais a seleção atual, com filtro por rótulos.

Nova rotina guarda TemplateRevisionId ou ChecklistRevisionId e os títulos V1. O novo FK composto
impede ligar uma competência a revisão de catálogo de outro escritório; check impede combinar
as duas origens. Campos de origem e títulos recebem AfterSaveBehavior.Throw nos dois SaveChanges.
Metadata de catálogo é lida da revisão imutável referenciada; títulos das etapas vêm da rotina,
inclusive no histórico. Não há backfill de origem ou alteração de competências anteriores.

## Transação e concorrência

Usar FiscalRoutineLock existente por cliente/competência. No lote, adquirir todas essas chaves
em ordem de cliente e autorizar todos os clientes antes de acrescentar qualquer rotina.
Depois, adquirir a chave de conteúdo compartilhada com o publicador: fiscal-template por
escritório/família, ou fiscal-checklist por escritório para o padrão. Publicadores só adquirem
conteúdo; não passam a adquirir locks de rotina nem invertem a ordem.

Sob o lock de conteúdo, resolver novamente a revisão e comparar os IDs. Conflito exige nova
prévia e deixa o lote sem criação. Resolver uma vez para todas as novas rotinas, gravando
origem/snapshot/auditoria na mesma transação. Rotinas existentes são preservadas; repetição
totalmente já existente é no-op após autorização e não exige reaplicar uma seleção antiga.

IDs são controle de versão, não credenciais. Autorizações e vigência são revalidadas no servidor.
Métodos anteriores permanecem compatíveis usando o padrão; novos formulários enviam confirmação
explícita. Conteúdo regulatório, recorrência, novo workflow e classificação automática ficam fora
desta entrega. A divisão parcial de FiscalRoutineService isola seleção sem criar outra camada.

## Migração e verificação

Migration 20261118000400_AddFiscalRoutineTemplateOrigin é aditiva e mantém NULL em rotinas antigas.
Down com origem utilizada é recusado. Testes exercitam abertura/lote, limites de pesquisa, vigência,
prévia desatualizada, autorização, concorrência/idempotência, origem/títulos imutáveis, FK/check
no PostgreSQL e preservação de competências na atualização. Docker permanece sem novos comandos.

Operação e roteiro dirigido: [seleção por competência](../fiscal-model-selection.md).
