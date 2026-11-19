# ADR 0026 — Catálogo fiscal com revisões imutáveis

Data: 18/11/2026. Estado: aceito para homologação local. Rastreamento: #189/#181.

## Decisão

Adicionar um catálogo independente do modelo padrão do escritório. Cada família tem TemplateId
estável e revisões acrescentáveis por administrador ativo, com nome, serviço/perfil informativos,
competência inicial, títulos V1, autoria e instante. Preservar WorkflowVersion/TotalSteps/StepOrder
das rotinas existentes; não alterar geração/início nesta fatia.

Serviço e perfil são rótulos do escritório, não regras tributárias ou classificação automática.
Permanecem iguais nas revisões de uma família. A nova vigência é estritamente posterior à última
publicada; a revisão aplicável a uma competência será a de maior início até aquela competência.
Não há sobreposição ambígua por início igual; correções são novas revisões de início posterior.
Não permitir retificação retroativa silenciosa ou remoção de revisão já publicada. A necessidade
de corrigir conteúdo dentro da mesma competência exige escopo/decisão próprios antes de ampliar
esse contrato; não presumir que publicar um novo início corrige a competência anterior.

O usuário confere uma prévia sem persistência e confirma publicação explícita. O servidor
revalida tudo na publicação. ExpectedRevision e advisory lock transacional por escritório/família
serializam concorrência; tentativa desatualizada recebe conflito, sem duplicar/sobrescrever.
Esse lock é independente do FiscalRoutineLock e não muda seu contrato ou ordem nas rotinas.

Listagem/histórico paginados e consultas por escritório, com autorização de administrador
revalidada no serviço. Títulos são codificados no Razor; POST usa antiforgery e páginas sem cache.
Revisões têm proteção contra Modified/Deleted nos SaveChanges síncrono e assíncrono, em linha
com os históricos atuais. SQL administrativo e ferramentas fora do contexto exigem seus próprios
controles; a proteção da aplicação não é trigger de banco.

Migration aditiva, sem alterações em competências/padrão existentes; Down com revisões é recusado.
Publicação grava revisão e auditoria na mesma transação. Usa PostgreSQL e camadas atuais, sem
nova dependência, tarefa em background, regra regulatória ou engine genérica.

## Consequências e próxima fatia

Há um catálogo consultável e auditável antes de mudar a criação de competências. A próxima PR
deverá preservar a revisão/origem e os títulos selecionados na própria rotina e revalidar vigência
na confirmação; não buscar sempre o último título do catálogo ao exibir história. Mudanças de
quantidade/ordem das etapas continuam fora do V1 e exigem definição/migration/testes próprios.

Operação, testes e limites: [guia do catálogo](../fiscal-template-catalog.md).

Evolução: a seleção explícita e origem por competência foram implementadas no
[ADR 0027](0027-fiscal-model-selection.md), preservando os limites do catálogo e do V1.
