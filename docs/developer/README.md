# Guia do desenvolvedor

## Homologar a v0.6

O roteiro de [validação local](../local-validation.md#homologação-do-fiscal-departamento-pessoal-e-contábil) reúne os cenários contábeis e a regressão do Fiscal e do Departamento Pessoal.

## Plano de contas

O plano tem chave por cliente e código com grupos explícitos. A inclusão inicial usa uma transação e preserva os códigos existentes. A ficha e a competência levam ao mesmo plano. A autorização por cliente cobre consulta, cadastro e alteração de estado.

## Comprovantes contábeis

O vínculo registra a versão imutável da categoria Contábil ou Financeiro da competência e preserva o título exibido na inclusão. As alterações usam a trava do mês e exigem acesso de edição. A remoção é lógica, com autoria e horário. Após a revisão, os comprovantes ficam disponíveis para consulta.

## Competência contábil

A rota interna `/clients/{id}/accounting-month` reutiliza o escopo de cliente e as categorias de Documentos. A abertura usa a chave cliente e mês. A atualização bloqueia a linha da competência antes de editar checklist, pendências ou revisão. A revisão guarda autoria e horário. A lista de documentos acompanha a classificação atual do mês.

## Reconciliação fiscal por arquivos

A página usa as permissões de consulta da ficha do cliente. Cada arquivo aceita até 256 KiB e 2.000 registros em UTF-8. O CSV normalizado usa `competencia;cnpj;chave;valor`, com competência ISO e valor decimal com vírgula. A chave de comparação é o par estabelecimento e chave de acesso. A prévia rejeita linhas fora da competência e chaves duplicadas em cada origem. Nenhum arquivo ou valor é gravado pela comparação.

## Entrega fiscal fora do portal

A entrega usa a trava da competência e aceita versões fiscais analisadas do mesmo cliente, escritório e mês. Cada versão tem um registro por rotina. A rotina mantém a versão por FK e grava o evento de auditoria na mesma transação. O canal da entrega é independente da publicação em Documentos.

## Apuração fiscal externa

`FiscalRoutine.RecordExternalProcessing` preserva a ordem da conferência e recebe a confirmação após a liberação. A gravação usa a trava por cliente e competência e salva o registro com o evento de auditoria na mesma transação. Reenvios com a mesma referência preservam o registro original. O SLA continua medindo a liberação.

## Atendimento fiscal pelo escritório

A rota `/clients/{id}/requests/fiscal` abre uma solicitação `Fiscal` com autoria interna e canal de recebimento. `OpenOfficeRequestHandler` compartilha a verificação de cliente e a gravação inicial entre solicitações fiscais e admissões. A decisão fora do portal reutiliza o estado de aprovação e o histórico interno. A configuração de origem existente comporta o fluxo sem migração.

## Abertura de admissão pelo escritório

A aplicação de um perfil usa o mesmo bloqueio da linha do escritório que os ajustes individuais. O serviço grava as seis opções em uma transação com um evento de auditoria que contém o perfil escolhido e os valores anteriores e aplicados. A prévia é somente leitura. A confirmação compara as seis opções exibidas com as opções atuais sob o bloqueio e recusa uma prévia desatualizada. Reaplicar um perfil já configurado não duplica a auditoria.

O acesso dos clientes à área de solicitações é configurado por escritório e auditado. O portal verifica a opção nas páginas e na API. A listagem usada pelo painel, documentos, conversas e notificações retorna uma lista vazia quando a área está desativada. A opção de abertura fica preservada para quando o acesso for reativado.

A opção de reuniões para clientes é auditada e começa habilitada. A agenda, a recepção, os convites, a autorização de sala e o histórico de gravações verificam a configuração por escritório. O vídeo reavalia a autorização de sala ao sinalizar e durante a revalidação periódica. A reativação aproveita os atendimentos, os convites e as permissões de gravação existentes.

A disponibilidade de conversas por escritório é auditada. A página de Conversas, o envio em tempo real, o formulário da sala e a marcação de leitura revalidam a opção. A leitura de estado para clientes omite mensagens, contadores e alertas de conversa durante a pausa. A sala continua revalidando o atendimento enquanto o chat está oculto.

O acesso à área de documentos no portal é configurável por escritório, com auditoria. A listagem e o download de documentos verificam a configuração também quando usados pela sala de reuniões. O portal omite metadados de documentos no painel e nas solicitações quando a área está desativada. Visualização e download de arquivos analisáveis, envios e vínculos são verificados nas rotas correspondentes.

A configuração de envio no portal é independente da abertura de novas solicitações. A página administrativa registra mudanças na auditoria. O portal verifica a configuração do escritório nos POSTs de envio individual, em lote e de anexos, antes de processar arquivos. O padrão da migração preserva o envio existente.

A migração de configuração por escritório mantém a abertura no portal habilitada por padrão. A página administrativa audita alterações em transação. O `OpenServiceRequestHandler` valida a configuração do escritório do cliente antes de persistir solicitações genéricas ou admissões, inclusive pela API.
O Departamento Pessoal e a lista de solicitações usam a mesma projeção de comprovantes. A indicação da versão, a entrega por Documentos e a atividade de entrega fora do portal determinam a situação exibida por vínculo e a contagem de pendências do cliente.

A confirmação externa de alteração de cargo identifica a revisão exata e guarda autor, horário e referência opcional. Confirmação e cancelamento usam a mesma trava da admissão. Repetir a confirmação com a mesma referência preserva o registro; uma referência diferente gera conflito. A migração mantém previsões legadas e bloqueia o downgrade depois de uma confirmação.

A página de Departamento Pessoal combina os filtros GET `trabalhador` e `entregaPendente` sobre o conjunto autorizado do cliente. A seleção por vínculo usa `PayrollEmploymentSnapshot.HasPendingReceiptDelivery`. As ações de previsão de cargo voltam ao cartão preservando os filtros ativos.

O filtro de entregas pendentes em Solicitações combina o estado do pedido, o retorno externo aceito e a entrega da versão indicada. Usa a versão entregue em Documentos e a atividade de entrega fora do portal da mesma versão. Um registro de entrega bem-sucedido volta ao cartão na lista geral de admissões.

Na lista de solicitações do cliente, o filtro opcional de origem usa os campos de autoria depois da consulta autorizada. O formulário inclui o filtro nos POSTs e o redirecionamento volta ao cartão na mesma lista. Solicitações avulsas ficam fora dos dois filtros de origem.

`AddAdmissionReceiptHandoff` associa o registro de entrega offline à versão exata do comprovante. A gravação usa o bloqueio da solicitação, verifica a indicação atual e o vínculo com o documento e preserva um registro por versão. O portal omite a atividade interna. O downgrade é bloqueado após o primeiro registro de entrega.

O escritório pode registrar uma decisão recebida fora do portal em uma admissão interna com aprovação pendente. A gravação atualiza a aprovação e o histórico na mesma transação. O registro identifica o colaborador e mantém os detalhes da comunicação no histórico interno. O formulário identifica a solicitação de aprovação exibida, e o EF verifica a data e o estado da aprovação ao gravar.

A rota `/clients/{id}/requests/admission` usa a política `OfficeMember`. `OpenOfficeRequestHandler` verifica a carteira e a permissão de edição antes de abrir a admissão. `AddOfficeServiceRequestOrigin` mantém o contato dos pedidos do portal e permite autoria do escritório com canal de recebimento. A constraint exige exatamente uma origem. A primeira atividade usa o autor autenticado, e ator interno e canal de entrada ficam disponíveis na projeção do escritório. O downgrade é bloqueado se houver pedidos abertos pelo escritório.

## Desligamento

O desligamento registra o último dia inclusivo, o autor e o horário no vínculo. A gravação usa a mesma trava que férias, afastamentos e alterações de cargo. Eventos ativos que ultrapassem o fim do vínculo impedem o registro. A migração aditiva protege o histórico no downgrade.

## Afastamentos

A página interna e o serviço usam o cliente e a admissão para delimitar o vínculo. Os comandos compartilham a trava da admissão. O banco reforça a unicidade por data inicial, impede dois registros em aberto e exige autoria e horário para o encerramento. A migração protege o histórico no downgrade.

## Planejamento de férias

A agenda mensal combina os vínculos e períodos consultados pelo serviço autorizado do cliente. A filtragem usa interseção inclusiva com o mês, exclui períodos cancelados e abre o vínculo sem o filtro de entregas pendentes.

`PayrollVacation` registra os limites inclusivos do período e o cancelamento com autoria, horário e motivo. A FK composta liga o período ao vínculo do cliente. O serviço usa a trava da admissão tanto na inclusão quanto no cancelamento, consulta a sobreposição dentro da transação e trata reenvios idênticos sem duplicar o período. A migração protege o downgrade quando há registros.

A confirmação de férias usa a mesma trava da admissão que o cancelamento. A referência opcional normalizada identifica reenvios, e a migração protege a autoria e impede a coexistência de confirmação e cancelamento. Períodos confirmados continuam sujeitos à regra de sobreposição dos períodos ativos.

## Competência mensal da folha

`AddPayrollMonths` cria uma competência por cliente e primeiro dia do mês, com autoria e horário da abertura e do registro externo. A página interna usa `IClientPayrollMonthService`. A abertura usa inserção idempotente e o registro externo atualiza somente competências pendentes. Reenvios idênticos preservam o autor original e uma referência diferente exige tratamento de conflito. O teste `Payroll_month_opens_once_and_records_the_external_processing_in_the_office` cobre concorrência na abertura, validação e acesso.

`AddPayrollMonthItems` cria pendências internas com FK composta para cliente e competência. A criação reaproveita um título igual no mesmo mês. A resolução atualiza somente itens abertos no escopo informado, guarda autor e horário e preserva o resultado em reenvios. A migração protege o downgrade após o primeiro registro. O teste integrado cobre criação, duplicidade, rejeição em outro mês e resolução.

`AddPayrollMonthDocuments` vincula a versão exata dos recibos e guias. O serviço verifica grupo Departamento pessoal, cliente, escritório e mês na inclusão. O índice parcial restringe cada versão a um vínculo ativo por competência. A remoção lógica mantém autor, horário e histórico, e a FK preserva a versão. O download usa a autorização de Documentos.

`AddPayrollMonthClosure` registra data e autor do fechamento. O serviço exige processamento externo e ausência de pendências abertas. Fechamento, processamento, pendências e documentos compartilham a trava de linha da competência. A trava garante que o fechamento e uma edição concorrente sejam avaliados em ordem. O mês fechado é consultável, e o downgrade preserva os fechamentos registrados.

A tela de competências usa `PayrollMonthSnapshot.IsReadyToClose` para o resumo de fechamento e a exibição da ação. O serviço de escrita revalida o processamento e as pendências no momento do fechamento, sob a trava da competência.

## Checklist no pedido de admissão

O formulário dedicado grava o identificador opcional `ServiceRequestKind.PayrollAdmission` na abertura da solicitação `Payroll`. O agregado e o PostgreSQL validam a combinação. O identificador é levado aos snapshots da solicitação e habilita o checklist no portal e a identificação na lista do escritório. O formulário genérico continua criando solicitações avulsas.

A migration `AddServiceRequestKind` adiciona a classificação opcional. A migration `AddAdmissionReview` inicia todos os itens como **A conferir** e protege o downgrade após a primeira atividade de revisão. As quatro flags têm valores persistidos estáveis. `AdmissionReviewService` verifica a carteira e a permissão de escrita, bloqueia a linha da solicitação em uma transação PostgreSQL e grava a marcação com a atividade interna no mesmo commit. O reenvio do mesmo estado é idempotente. A projeção do portal retira a atividade interna e preserva apenas o checklist informativo.

O teste de integração `Admission_review_preserves_independent_items_and_hides_internal_history_from_the_portal` verifica POST autenticado, alterações concorrentes, reversão, idempotência, rejeição de pedido avulso e visibilidade nos dois portais.

## Entrada de admissão no portal (#217)

A migration `AddPayrollEmployment` cria `payroll_workers` e `payroll_employments`. O vínculo previsto usa o ID da solicitação como chave e a FK composta restringe solicitação e trabalhador ao mesmo cliente. O registro é uma operação interna sujeita à permissão de alteração e ao bloqueio de linha compartilhado com o checklist. Novo cadastro, vínculo e atividade são gravados juntos. Reenvios retornam o vínculo existente. O downgrade é bloqueado após o primeiro cadastro.

A migration `AddAdmissionExternalProcessing` inicia os vínculos existentes como `AwaitingSend`. O escritório registra ações manuais em `AdmissionEmploymentService`. O vínculo transita para enviado, aceito ou rejeitado. Rejeições permitem novo envio. Cada ação confirma a versão apresentada na tela sob o bloqueio da solicitação e grava estado e histórico na mesma transação. A referência opcional é interna. A projeção do portal descarta a atividade e o downgrade preserva transições registradas.

A migration `AddAdmissionReceipt` permite indicar uma versão exata após retorno aceito. O serviço verifica cliente, escritório e vínculo ativo na indicação. A FK protege a versão apontada. A indicação e a atividade são salvas juntas sob o bloqueio da solicitação. Uma confirmação desatualizada não sobrescreve a versão atual. A projeção do portal omite a atividade, e a indicação usa o download autorizado do escritório. O downgrade é bloqueado após gravar um comprovante.

O cartão do pedido calcula a situação de entrega comparando a versão indicada com `DeliveredVersionId` e com a versão mais recente do snapshot de Documentos. O atalho leva ao documento autorizado. A comparação fica na leitura do cartão e reaproveita as operações existentes de conferência e entrega.

A página Razor `/portal/requests/admission` usa a política `ClientPortal` e envia cargo, nome e data ao fluxo de abertura via `OpenServiceRequestHandler`. O cliente e o contato vêm da sessão. O tipo persistido é `Payroll`, com prioridade normal. A migration `AddAdmissionIntake` adiciona três colunas opcionais. Novas admissões gravam os três campos juntos com a solicitação e preservam a descrição usada no portal. O PostgreSQL recusa dados parciais ou em outro tipo de pedido. O downgrade é bloqueado após o primeiro registro estruturado. Pedidos anteriores mantêm as três colunas nulas e exibem a descrição. Os testes de integração verificam as duas telas, a preservação dos pedidos anteriores e a proteção do downgrade.

A regressão da #212 usa os serviços fiscais registrados na aplicação, pedidos HTTP autenticados e um banco PostgreSQL descartável. Para executar apenas esse cenário após o build Release, use `dotnet test tests/AccountingOffice.IntegrationTests -c Release --no-build --filter FullyQualifiedName~Fiscal_closing_preserves`. O aceite completo segue o [procedimento local](../local-validation.md).

## Consulta de trabalhadores e vínculos de DP

A página `/clients/{id}/payroll` usa a política `OfficeMember` e o mesmo serviço de leitura autorizado da admissão. Os vínculos são agrupados pelo identificador do trabalhador. Cada linha usa cargo, data prevista e ID do pedido persistidos no vínculo. A leitura não exige migração. O teste integrado da admissão cobre a lista vazia, dois vínculos do mesmo trabalhador, links e restrição de acesso ao portal cliente.

A migration `AddPayrollJobChanges` cria o histórico de previsões. `AddPayrollJobChangeCancellation` acrescenta revisão, cancelamento com motivo, autor e horário e índice único para a previsão ativa por cliente, vínculo e data. A operação exige permissão de alteração e trava a solicitação. O planejamento exige retorno aceito. Repetir uma previsão ativa reaproveita o registro. A previsão cancelada permanece no histórico e pode ser sucedida por uma nova revisão na mesma data. O cancelamento identifica a revisão exata e o downgrade preserva os registros.

Os registros de cada incremento abaixo descrevem sua situação na época da entrega.

## Agregação de SLA por competência (#210)

FiscalMetricsQuery mantém uma consulta SQL e acrescenta LEFT JOIN 1:1 de FiscalRoutineSla.
Agrupa situações e conserva os totais/paginação anteriores. FiscalSlaMetrics explicita denominador
Met+Breached; sem base não há percentual. Parâmetro temporal usa o mesmo IApplicationClock,
alinhando a precisão de microssegundos do PostgreSQL sem perder o limite inclusivo. Resultado
persistido independe do relógio atual. NoStore/escopo/escape mantidos; nenhuma escrita/migration.
[Guia](../fiscal-metrics.md)/ADR0034. Docker, mídia e recuperação não foram alterados; validação
pertinente por PostgreSQL/HTTP e suíte/cobertura/guard async locais. CI continua manual.


## Recuperação nativa do SLA e validação combinada (#204/PR #205)

PR de SLA atualizada sobre a main com indicadores. O cenário dirigido de recuperação agora preserva
quatro estados de SLA, todos os campos e auditoria, consulta HTTP, acesso do portal, retomada e
proteção terminal sync/async. Scripts nativos usam pg_dump/pg_restore, tar e destino descartável
novo com TRX aprovado obrigatório. A evidência funcional local combina suíte/cobertura/guard async,
publicação Release e recuperação real; não declara imagem/containers Docker aprovados.
[Procedimento](../native-recovery-validation.md), [roteiro v0.3](../validation-v0.3.md).
A integração funcional segue a política local; construção da imagem/homologação de implantação
continuam registradas separadamente. Worker, imagem, Compose e opções de produção não mudaram.


## SLA explícito de liberação fiscal (#204)

IFiscalRoutineSlaService compartilha FiscalRoutineService/DbContext scoped. FiscalRoutineLock
serializa configuração, cancelamento e liberação. Fuso vigente confirmado no POST; OfficeLocalTime
converte minuto local recusando DST ambíguo/inexistente. Meta UTC/fuso, versão esperada e auditoria
FiscalSlaAudit Before/After/Reason; resultado capturado no mesmo SaveChanges da etapa final.
Autorização sem tracking e reload após espera. Resultado terminal protegido sync/async, histórico
por versão e FKs compostas. Migration20261123000100 aditiva sem backfill e Down após uso recusado.
[Guia](../fiscal-routine-sla.md), [ADR0033](../decisions/0033-explicit-fiscal-release-sla.md).
Sem worker, mudança de DueDate, V1 ou comandos Docker. Indicadores/homologação seguem separados.


## Indicadores fiscais somente leitura (#208)

IFiscalMetricsQuery/FiscalMetricsQuery aplica autorização SQL vigente, LEFT JOIN por competência
e GROUP BY no PostgreSQL. Any de atribuição evita duplicação; memória recebe apenas grupos por
responsável, usados para totais e paginação50 consistente. Relógio/fuso em IApplicationClock e
OfficeTimeZoneResolver. Razor NoStore, filtros validados, nomes escapados; sem escrita/tracking.
[Guia](../fiscal-metrics.md), [ADR0034](../decisions/0034-read-only-fiscal-metrics.md).
Sem migration, pacote, worker, Docker/armazenamento/mídia alterados; validação local pertinente
com PostgreSQL/HTTP/cobertura/guard async. Imagem Docker não construída neste executor.
A PR #205 integrou o SLA e validou a recuperação nativa. A #204 acompanha imagem e execução em Docker; a #195 acompanha a homologação da recorrência.


## Validação local e Actions manual (#206)

Por solicitação do responsável, CI é somente workflow_dispatch; push/PR não iniciam jobs.
Os mesmos jobs permanecem disponíveis manualmente no GitHub, sujeitos a franquia/orçamento.
O padrão é validar localmente e registrar commit, comandos, resultados e limitações na PR.
Cobertura global >=85%, guard async e verificações pertinentes de Docker/recuperação continuam
exigidos. [Procedimento local](../local-validation.md). Alteração apenas de workflow/documentação
pode ser conferida por YAML/diff; isso não valida automaticamente código funcional pendente.


## Dependências entre competências (#202)

IFiscalRoutineDependencyService compartilha FiscalRoutineService/DbContext scoped. Vínculos manuais
para competência estritamente anterior do mesmo cliente, sem ciclos ou alteração da V1. Cadastro:
nonce lock antes de FiscalRoutineLock; cancelamento/liberação usam a mesma trava fiscal. Autorização
AsNoTracking e rotina recarregada após espera. Gate final no backend; pré-requisito terminal permite
consulta sem lock adicional. Vínculos/auditoria atômicos, marcos preservados nos dois SaveChanges,
FKs compostas/índice parcial ativo, limite20 e paginação50. Migration20261122000300 aditiva sem
backfill; Down após uso recusado. [Guia](../fiscal-routine-dependencies.md),
[ADR0032](../decisions/0032-fiscal-routine-release-dependencies.md). Docker sem mudanças.


## Calendário manual de obrigações (#200)

IFiscalObligationService/FiscalObligationService: autorização EF vigente por carteira, filtros SQL e
paginação50. Cadastro por nonce, versão de controle e trava por obrigação; escrita/auditoria humana
atômicas. FiscalObligationAudit mantém Before/After/Reason; índice parcial por objeto/versão impede
histórico duplicado e ordena sem depender do relógio. Referência textual sem fetch. Competência e
autoria inicial imutáveis; exclusão bloqueada nos dois SaveChanges, auditoria acrescentável existente.
Migration20261122000200 aditiva com FKs compostas e Down após uso recusado. Não escreve nas rotinas
nem usa seus locks; dependências/SLA exigem PR própria. [Guia](../fiscal-obligation-calendar.md),
[ADR0031](../decisions/0031-manual-fiscal-obligation-calendar.md). Docker sem novas opções/serviços.

## Processador mensal com autorização operacional (#198)

IFiscalAutomationService registra monthly-generation-v1 com prévia/aceite de calendário, limites e
origem exata. FiscalAutomationProcessor coordena scopes novos para claim, execução e falha; engine
serializa por FiscalRecurrenceLock antes de FiscalRoutineLock/conteúdo. Claim imutável/lease durável,
recibo fiscal-monthly-v1 sem impersonação; rotina/planejamento/recibo/cursor/política atômicos. Controle
esperado acompanha avanços automáticos, mas mudanças assistidas/autorizações/fontes/fuso/acesso bloqueiam.
Lease2min, timeout1min, até3 tentativas com esperas1/5min e backlog de até2 meses anteriores. Histórico
fiscal reúne autoria humana e sistema; origens/progresso existentes não mudam. Migration20261122000100
aditiva, FKs compostas, proteções sync/async e Down após uso recusado. LastChangeWasAutomatic distingue
autoria; UpdatedById conserva último humano, sem forjar autoria de execução. [Guia](../fiscal-monthly-automation.md),
[ADR0030](../decisions/0030-fiscal-monthly-automation.md). FiscalAutomation.Enabled=false; Compose expõe
FISCAL_AUTOMATION_ENABLED=false por padrão. Sem serviço/cron novo, comandos iguais. Homologação #195 pendente.

## Preparação da autorização automática (#196/#195)

IFiscalAutomationApprovalService mantém decisões humanas imutáveis com sequência, versão,
competência inicial, responsável, origem exata e fuso. A política monthly-preparation-v1 não é
executável; MatchesCurrentConfiguration é diagnóstico, não capacidade para worker. Prévia não
grava; aprovação exige confirmação e revalida modelo/autorização sob FiscalRecurrenceLock,
FiscalRoutineLock e conteúdo. Revogação preserva snapshot original. Decisão/auditoria atômicas;
proteção nos dois SaveChanges, FKs compostas e Down após uso recusado. Migration
20261121000100_AddFiscalAutomationApprovals, sem backfill ou mudança no modo Assisted.
[Guia](../fiscal-automation-approval.md), [ADR 0029](../decisions/0029-fiscal-automation-approval-preparation.md).
Docker permanece igual. Na fatia #196 não havia worker. A operação agora existe na #198, com autorização própria
e gate global false; homologação continua na #195.

## Recorrência assistida (#193)

IFiscalRecurrenceService/FiscalRecurrenceService mantêm configuração por cliente, versão de
controle, cursor e recibos imutáveis. Modo Assisted explicitamente sem worker. Compartilha o
DbContext e a transação do FiscalRoutineService concreto/interface (mesma instância scoped).
Ordem: lock de recorrência, FiscalRoutineLock, conteúdo. Criação/planejamento/recibo/cursor/auditoria
atômicos; bloqueio de negócio exige revisão, erro técnico reverte tudo e requer novo escopo.
Migration 20261119000100_AddFiscalRecurrences aditiva; Down com configuração/recibos é recusado.
[Guia](../fiscal-recurrence.md), [ADR 0028](../decisions/0028-assisted-fiscal-recurrence.md).
Docker sem mudança de comandos/dependências. Automação exige consentimento e auditoria próprios.

## Catálogo e seleção fiscal (#189/#191)

Catálogo administrativo publica revisões imutáveis. FiscalRoutineService agora resolve a revisão
por competência e confirma IDs explícitos sob FiscalRoutineLock seguido do lock de conteúdo.
O lote valida todos os clientes e a seleção antes de acrescentar novas rotinas; existentes são
no-op. APIs anteriores continuam usando o padrão, sem selecionar catálogo implicitamente.
Migration aditiva 20261118000400_AddFiscalRoutineTemplateOrigin: origem opcional, FK composta
por escritório e check de origem única; sem backfill e com Down recusado após uso.
Origem/títulos são imutáveis nos dois SaveChanges; histórico lê a revisão referenciada e os
títulos da rotina. [Guia](../fiscal-model-selection.md), [ADR 0027](../decisions/0027-fiscal-model-selection.md).
Docker mantém os comandos. Recorrência assistida disponível na #193; automação permanece na #181.

## Arquitetura futura de conhecimento regulatório (#187)

O [ADR 0025](../decisions/0025-regulatory-knowledge.md) define GitHub para revisão,
pacotes aprovados para distribuição e PostgreSQL para consulta/avaliações autorizadas.
Importador periódico de dados e avaliador determinístico entram em fatias futuras; IA propõe
conteúdo, com revisão profissional. Começar por prova vertical interna de escopo limitado.
Sem código, migration, dependência, rotina de 12 horas ou mudança de Docker nesta decisão.

## Restauração dirigida de gravações (#173)

Implementado harness obrigatório no job Docker: banco e volumes descartáveis separados,
backup/restore pelos scripts operacionais, mídia sintética válida e registros reais de
termos, concessões, revogação, remoções concluídas/pendentes e quota. TestServer de origem
é encerrado antes da cópia; o de destino usa conexão EF explicitamente substituída e
validada, sem reset do banco restaurado. Verifica HTTP/range/download, isolamento, retomada
e marcadores contra escrita atrasada. A etapa exige um TRX com cenário realmente aprovado.
Guia: [restauração dirigida](../recording-restore-validation.md). A suíte normal identifica
o caso como dependente do harness; o job Docker o executa obrigatoriamente. Sem migration
ou mudança nos comandos Docker do produto. Próximo aceite: homologação do operador no
ambiente real; depois retomar o desenvolvimento da v0.3 pela #181. #180 segue adiada.


## Retenção e limpeza de gravações (#173)

Remoção manual confirmada pelo administrador e expiração por idade opt-in foram
implementadas em uma fatia separada. Exclusão automática permanece false. O overlay
LAN habilita a capacidade de limpeza, sem agendar nada por idade. Pedidos bloqueiam
novos acessos e preservam auditoria; arquivos em uso adiam a limpeza. RemovedAt só é
confirmado após apagar os arquivos, sob a trava de quota, sem reescrever os recibos.

Leases de arquivo compartilhados protegem uploads, montagem e streams HTTP; a limpeza
exige lease exclusivo e suporte real à exclusão mútua. Marcadores permanentes impedem
escritas atrasadas. Falhas, arquivos desconhecidos e symlinks preservam a reserva. A
migration 20261118000200_AddRecordingRemovals é aditiva e recusa Down após uso.

Guia de configuração, teste descartável, limites e recuperação:
[retenção](../recording-retention.md), ADR 0024. A restauração dirigida de metadados reais junto da mídia é coberta pelo harness acima;
a homologação operacional do ambiente real continua na #173.
Não habilitar produção nem retomar a revisão de navegação #180 por inferência.


## Histórico e acesso às gravações (#173)

Implementados histórico paginado, reprodução WebM por range, download e concessões
individuais por contato. Ready não concede acesso: equipe ativa com carteira atual
(ou admin), exceto Viewer, consulta mídia privada; clientes só acessam por concessão
explícita de assistir e/ou baixar. Revogação/inativação bloqueiam novas requisições.
A autorização histórica não reutiliza a janela da sala ao vivo. O HTTP revalida a sessão
pelo security stamp; o serviço revalida identidade, empresa, carteira e concessão.

Recordings:HistoryEnabled é independente de captura/vídeo; false por padrão e true no
HTTPS LAN por LAN_RECORDING_HISTORY_ENABLED. Migration aditiva
20261118000100_AddRecordingAccess preserva capturas/jobs/mídia e adiciona concessões
com FKs compostas por empresa e auditoria tipada imutável nas duas formas de SaveChanges.
IRecordingMediaStorage abre o arquivo final, confere tamanho/hash no mesmo handle e
transfere um stream seekable ao HTTP; cada range também faz verificação integral.

Roteiro e limites: [histórico](../recording-history.md), ADR 0023. Atualização Docker
permanece igual e gravações Ready anteriores podem ser usadas. Há custo de leitura por
requisição; assistir não oferece DRM nem revogação de bytes já entregues. #173 continua
aberta para homologação operacional; a restauração dirigida está no harness acima; retenção e quota evoluíram
na fatia acima. Não declarar
homologação física, produção ou revisão de navegação #180 concluídas.


## Finalização privada persistente (#172)

Complete enfileira um RecordingFinalization na transação do recibo; uploads completos
antigos sem job também entram na fila. Capture permanece AwaitingValidation e imutável.
O job tem Pending/Processing/Ready/Failed, no máximo três tentativas e reserva de cada
cópia sob a mesma trava/quota do upload. Reservas antigas permanecem cobradas de forma
conservadora até uma remoção concluída. A fatia de retenção descrita acima permite
liberação supervisionada sem reescrever o contador do job.

Worker opt-in, temporários privados por tentativa, locks PostgreSQL dedicados e número
de tentativa protegem retomada/concorrência. O compositor v2 é montado por streaming,
hash conferido antes/depois de inspeção, FFprobe conta frames dos dois streams e FFmpeg
decodifica o arquivo inteiro. Só então rename e resultado interno Ready. A entrega de histórico descrita acima oferece
rotas autorizadas separadas; não há concessão automática a participantes.

Base/público mantêm finalização false; HTTPS LAN usa
LAN_RECORDING_FINALIZATION_ENABLED=true por padrão. LAN_RECORDING_ENABLED=false ou
vídeo desligado também impedem processamento. Comandos Docker permanecem iguais;
migration aditiva 20261117000100_AddRecordingFinalizations é aplicada no perfil habitual.
FFmpeg/ffprobe passam a integrar a imagem, com versões/flags/copyrights registrados.

Guia: [finalização](../recording-finalization.md). ADR 0022. Reunião longa, aparelhos/redes
e recuperação do ambiente real continuam pendentes. #173 segue para homologação
operacional, com restauração dirigida automatizada no CI após as fatias de histórico e retenção descritas acima.
Revisão de navegação #180 permanece adiada.

## Conferência e concatenação de blocos (#172)

RecordingChunkStorage.CopyVerifiedAsync valida escopo da captura, ordem contígua,
quantidade, tamanho individual/total e SHA-256 do manifesto antes de escrever.
Copia cada bloco com buffer de 64 KiB e confere tamanho e hash no mesmo handle de
leitura. O chamador é dono do stream de destino e deve descartar sua área temporária
em qualquer falha, inclusive cancelamento: bytes anteriores à falha podem ter sido escritos.
Nunca conectar esse destino diretamente a uma resposta HTTP ou a um arquivo publicado.

Complete reutiliza essa implementação com Stream.Null; não cria uma segunda cópia
persistente, não muda quota, schema, autorização, recibos ou estado final.
Os testes conferem os bytes concatenados, limite de escrita, corrupção, manifesto,
falha de destino e cancelamento. Os bytes sintéticos de cabeçalho não provam mídia válida.

A concatenação é reutilizada pelo job persistido descrito acima. A fatia inicial da PR #178
não adicionou decoder; a finalização agora usa FFmpeg/ffprobe e resultado separado do recibo.
Reprodução/download e retenção autorizados estão descritos nas respectivas fatias acima.

## Captura e envio privado em homologação local

A sala oferece Iniciar gravação ao responsável no Chrome/Edge desktop. Exige política
recording-browser-v2 confirmada por todos os admitidos e todos conectados ao vídeo.
A política v1 não é reutilizada. O compositor de produção gera canvas 960x540 a 12 fps,
mistura uma faixa de áudio por participante e usa WebM VP8/Opus (500 kb/s de vídeo,
64 kb/s de áudio). Áudio, câmera e tela seguem os controles da chamada. Parar a
gravação libera apenas recursos próprios; não para câmera/microfone do atendimento.

Recordings.Enabled permanece false na base/público. compose.https.lan.yaml usa
LAN_RECORDING_ENABLED=true por padrão; habilitação exige Development e vídeo LocalTesting.
Estado efêmero de presença exige uma instância; não habilitar várias réplicas.

O backend persiste lease, recibos e retrato de identidades com hash de security stamp,
sem SDP/ICE ou tokens. Versão de presença muda em cada entrada/saída, inclusive uma
troca transitória entre consultas. Mudanças de confirmação, identidade, carteira, contato,
prazo ou composição interrompem o envio. Leases duram dez segundos e são renovados a
cada dois; worker verifica a cada três. Reinício sem presença não retoma uma captura.
Seal, enquanto a sala ainda está autorizada, abre vinte segundos imutáveis para
últimos blocos; não permite começar outra captura depois do fim. Revogação de
segurança continua bloqueando essa janela.

HTTP streaming com blocos de até 2 MiB (cliente corta em 1 MiB), sequência, hash e
recibos idempotentes. A fila do navegador tem no máximo 8 MiB e três tentativas por bloco.
Quota inicial: 256 MiB por captura, 1 GiB reservado por escritório e dez segmentos por
atendimento. Caminhos opacos privados, arquivos 600 e diretórios de captura 700.
O volume accounting_recordings é separado de documentos e incluído no backup/restauração.
Não apague volumes para atualizar. Cópias que param o web interrompem capturas ativas.

Complete verifica manifesto ordenado, contagem, tamanhos, hashes de cada arquivo e
cabeçalho WebM. O estado do recibo é **AwaitingValidation**, nunca Ready. Montagem e validação pertencem
ao job separado acima; reprodução/download usam autorização histórica própria na #173.
Retenção e limpeza de mídia estão descritas na fatia acima. O cabeçalho
sozinho não prova reprodução válida. Arquivos parciais/interrompidos não são sucesso.
CanCapture do DTO de consentimento permanece false: consentimento sozinho não concede
a capacidade de mídia; Start exige a sessão/presença/lease e permissões atuais.

Guia operacional: docs/local-recording-testing.md. Testes nativos reutilizam o compositor
real com duas fontes sintéticas de áudio distintas e com os quatro fluxos WebRTC;
isso não substitui homologação física, métricas de CPU/banda, legibilidade e teste longo.

## Preparação da gravação: confirmações individuais

A sala oferece `/appointments/{id}/recording-consent`, em outra aba, para o responsável
solicitar confirmações dos participantes admitidos. Ninguém confirma por outra pessoa,
inclusive o responsável. A proposta e versão são persistidas por pedido; nenhuma confirmação
é herdada ao criar outro. Recusa/retirada cancela o pedido e preserva os marcos anteriores.
Admissão/revogação de convidados admitidos e encerramento invalidam na mesma transação,
sob a trava do compromisso. GET e mutações revalidam a sala e a composição atual; horários,
vínculos e permissões continuam exigidos. Novo convite pendente ainda não compõe o grupo.

Migration aditiva `20261116000100_AddRecordingConsents`: tabelas próprias de pedido e
confirmação, atores tipados, FKs por escritório/empresa/agendamento, índice de um pedido
ativo e proteção de política, composição, identidade e marcos contra alteração/exclusão.
Não usa o AuditEvent genérico, cujo ator é exclusivamente de equipe.

**Preparação não inicia gravação. `RecordingConsentOverview.CanCapture` permanece false.**
A preparação isolada não inicia captura. MediaRecorder, upload e lease foram integrados
na etapa de captura; finalização interna está descrita acima. Disponibilidade para assistir/baixar continua pendente.
Essa confirmação não concede acesso futuro à mídia. A captura deverá revalidar também
presença/composição real do vídeo, identidade/sessão, política e lease; não pode confiar em
State=Confirmed como capacidade de mídia. Não foi adotado prazo de retenção nem concessão
a clientes. Roteiro: docs/recording-consent-preparation.md. Próximas fatias da #172:
homologação do job persistido; o histórico/download da #173 estão descritos acima.

## Vídeo em grupo pequeno — implementação para homologação

`AppointmentVideo.GroupEnabled` libera convidados aceitos/admitidos para vídeo; por padrão
false no aplicativo e no Compose base/público. O overlay HTTPS LAN usa
`LAN_GROUP_VIDEO_ENABLED` (true por padrão). Até quatro pessoas, uma sessão por identidade/ator,
limite global de 64 sessões. `CanManageParticipants` permanece exclusivo do responsável.
`JoinSession` exige frontend de protocolo 2; `Join` legado só funciona sem grupo.
Registry e coordenador permitem pares do mesmo lado e notificam todos os peers da sala.
`PeerDetails`/`Participants` expõem apenas conexão opaca, nome e lado do participante autorizado.
O frontend mantém uma RTCPeerConnection/fila/ICE por par e usa ordem ordinal dos IDs para
perfect negotiation. Captura local única, tela compartilhada para todos e limpeza por par;
saída/revogação individual não interrompe os demais. Transporte perdido/encerramento libera tudo.

Não há mudança de esquema, novo pacote, gravação ou SFU. Estado efêmero de uma instância.
Testes nativos Chrome usam quatro contextos, câmera/microfone sintéticos e sinalização
controlada; autorização .NET e hub real são verificados separadamente. Homologação física de
quatro aparelhos, métricas e redes externas ainda pendentes. Guia: docs/local-https-testing.md.
As entregas de captura/finalização (#172) e histórico/download (#173) foram separadas;
retenção agora tem implementação opt-in; restauração dirigida tem verificação automatizada; homologação física continua pendente.

**Versão do documento:** 1.0  
**Estado:** v0.2 em consolidação; revisão de manutenção de 14/11/2026 em PRs encadeadas

## Decisões vigentes

- plataforma-alvo: .NET 10 LTS, ASP.NET Core e Entity Framework Core;
- banco: PostgreSQL;
- índice secundário de pesquisa: Meilisearch, nunca fonte transacional;
- arquitetura: monólito modular;
- execução e implantação: Docker;
- produto: web e integration-first;
- licença: proprietária, restrita ao uso interno da entidade autorizada;
- documentação: usuário, desenvolvedor e IA fazem parte da definição de pronto.

## Estrutura implementada

```text
src/
├── AccountingOffice.Domain/
├── AccountingOffice.Application/
├── AccountingOffice.Infrastructure/
└── AccountingOffice.Api/
tests/
├── AccountingOffice.ArchitectureTests/
├── AccountingOffice.DomainTests/
└── AccountingOffice.IntegrationTests/
```

- `Domain`: entidades, invariantes, autorização e eventos de domínio;
- `Application`: comandos, consultas, portas e orquestração transacional;
- `Infrastructure`: EF Core, PostgreSQL, Identity, repositórios e migrações;
- `Api`: endpoints HTTP, Razor Pages, políticas, tratamento de erros e health checks.

O domínio não referencia EF Core ou ASP.NET Core. Não existe repositório genérico: cada porta
representa uma necessidade real do caso de uso.

Os testes de arquitetura impedem dependências de Domain para camadas externas, de Application para
implementações e de Infrastructure para Api. `Api` permanece como raiz de composição.

## Convenções de manutenção

- Crie um teste independente por cenário: preparo de dados não chama outro teste funcional.
- Preserve a coleta de corpos async e execute o guard de cobertura; não reduza o mínimo de 85% para acomodar uma refatoração.
- Mapeie cada entidade em Persistence/Configurations. Proteções acrescentáveis ficam em Persistence/Protection e precisam valer no SaveChanges síncrono e assíncrono.
- A API valida sessão/claims e adapta HTTP. Consultas de leitura de mensagens usam contratos Application e implementações EF em Infrastructure, que revalidam a autorização vigente.
- Use IApplicationClock para regras temporais novas. O recibo de leitura passa a usar o relógio injetado; migração gradual dos demais pontos de infraestrutura pode ocorrer por módulo.
- Escritas na rotina fiscal e alertas usam FiscalRoutineLock.AcquireAsync dentro de transação explícita. Não replique a string da chave nem altere seu formato numa implantação gradual.
- WorkflowVersion, TotalSteps e StepOrder são copiados por rotina; a V1 tem três etapas e IDs estáveis. Uma futura versão precisa de nova definição, migração, teste de compatibilidade e autorização por carteira. A restrição do banco impede redefinir a V1.
- Mantenha títulos e progresso históricos. Enum representa identidade de etapa, não sua posição no fluxo.
- PRs encadeadas devem ser integradas na ordem #142, #144, #146, #148 e #150. Revalide a base após cada integração e preserve a separação dos diffs.

A semântica da visualização está no [ADR 0017](../decisions/0017-semantic-business-file-previews.md).
O [ADR 0014](../decisions/0014-meilisearch-secondary-index.md) continua tratando exclusivamente da pesquisa.

## Docker como caminho oficial

O projeto deve ser executável por contêineres em desenvolvimento, testes, homologação e produção.
Instalação direta no host poderá existir apenas como apoio de diagnóstico, nunca como único caminho
documentado.

Requisitos para a implementação .NET:

- `Dockerfile` multi-stage;
- imagem de runtime menor que a imagem de build;
- processo sem privilégios de root;
- health checks para aplicação e dependências;
- configuração por ambiente, sem segredo em imagem ou repositório;
- volumes explícitos somente para dados persistentes;
- serviços identificados por nome na rede do Compose;
- tags de imagem imutáveis em produção;
- Compose base e sobreposição específica de produção;
- migrações executadas de forma controlada;
- CI capaz de construir a imagem e executar testes em ambiente reproduzível.

## Executar a fundação .NET

```bash
cp .env.example .env
docker compose up --build
```

O arquivo `.env` é local e não deve ser versionado. A aplicação aceita somente dados fictícios.
Defina `MEILI_MASTER_KEY` com uma chave aleatória de pelo menos 32 caracteres. O Compose inicia
PostgreSQL e Meilisearch, aplica as migrações e expõe somente a aplicação na porta `8080`. O
Meilisearch não publica a porta `7700`. Abra
`http://localhost:8080/setup` para criar uma única conta administrativa com dados fictícios. A
senha deve ter pelo menos dez caracteres, incluindo maiúscula, minúscula, número e símbolo.

```bash
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

## Diagnóstico de falhas HTTP

Cada resposta recebe `X-Request-Id`, gerado pelo servidor. Respostas Problem Details
incluem o mesmo valor em `requestId`. A aplicação registra respostas HTTP 4xx e 5xx
em JSON no console, com horário UTC, método, modelo de rota, status e duração em
milissegundos. Para localizar a falha no Docker, filtre pelo identificador no PowerShell.

```powershell
docker compose logs --since 15m --no-color web | Select-String -SimpleMatch "IDENTIFICADOR"
```

O evento de falha usa o modelo da rota, como `/api/v1/clients/{clientId:guid}/contacts`.
Parâmetros, consulta, cabeçalhos recebidos e corpo ficam fora desse evento. Para exceções
500 tratadas, o registro associado usa o tipo e a pilha de chamadas. A mensagem da
exceção fica fora do log do tratador. Mantenha o acesso ao console restrito à equipe técnica.

Para verificar com dados fictícios, solicite uma rota inexistente, copie o cabeçalho
`X-Request-Id` da resposta e procure o valor nos logs. A linha deve indicar status 404
e rota `unmatched`. O teste HTTP também compara o cabeçalho, o Problem Details e o log
para um conflito em uma rota conhecida.

## Revisor opcional da rotina fiscal

`FiscalRoutine.ReviewerId` reserva a liberação final ao membro designado. A escolha é
opcional e deve ser diferente do responsável. `AssignReviewerAsync` usa a mesma trava
transacional da competência, revalida atividade, escritório, perfil e carteira, e registra
`fiscal_routine.reviewer_assigned` com IDs anterior/novo, competência e ator, sem nomes
ou conteúdo de documentos. A mesma permissão de alteração permite substituir ou remover
o revisor antes da liberação; isso é configuração operacional, não uma política imutável.

O POST `Reviewer` é separado do planejamento e exige antifalsificação. Alterar o prazo
preserva o revisor; escolher esse membro como responsável é rejeitado pelo domínio.
`CompleteAsync` fornece o ator autenticado ao domínio e revalida seu acesso antes da
liberação. Reenvios não duplicam eventos. A ordem e o bloqueio por pendências permanecem.
Perda de acesso do revisor exige nova designação ou remoção explícita; não há liberação
administrativa automática. Após a conclusão, mudanças de revisor são rejeitadas.

A migração aditiva `20261114000100_AddFiscalRoutineReviewer` cria uma FK opcional e
índice. Rotinas existentes começam sem revisor. O `Down` remove a designação; progresso,
prazo, responsável e auditoria permanecem. Uma reaplicação deixa os revisores vazios.
Use migração adicional se a correção precisar preservar a configuração.

Os testes cobrem domínio, POST, carteira, perfil, inatividade, acesso revogado, concorrência,
idempotência, histórico e reversão/reaplicação. Para homologar com duas contas fictícias,
defina um responsável e outro membro como revisor, conclua as duas primeiras etapas,
confira o bloqueio pelo responsável e libere pelo revisor. Valide a troca e remoção antes
da liberação em outra competência. O aceite manual continua pendente.

## Geração de rotinas por competência

A página `/clients/fiscal-routines/generate` usa `IFiscalRoutineService` para apresentar
a prévia e gerar as rotinas selecionadas. Exige membro ativo com permissão de alteração.
A prévia considera clientes ativos ou em onboarding e a competência padrão usa o fuso
do escritório. O POST revalida o acesso e a situação de todos os clientes.

A operação aceita até 100 identificadores, elimina duplicidades e adquire os mesmos
advisory locks da abertura individual, em ordem de cliente. A transação abrange o lote.
A abertura compartilhada registra `fiscal_routine.started` apenas quando cria a rotina.
Competências existentes preservam checklist, responsável, prazo e etapas. A entrega usa
o schema atual. O roteiro automatizado está em `OfficeTeamFiscalGenerationTests`.

Para homologar, gere uma competência fictícia para dois clientes, repita a operação e
confira a carteira e o histórico. Entre como colaborador para conferir o escopo de acesso.

## Justificativas de atraso fiscal

`IFiscalRoutineService.JustifyDelayAsync` valida alteração do cliente e uma rotina aberta
com prazo anterior à data local do escritório. O domínio limita o motivo a 1.000 caracteres.
As travas de operação e rotina serializam o identificador de envio e as mudanças concorrentes.
Repetir o mesmo identificador, autor e motivo normalizado retorna a operação já registrada,
inclusive após replanejamento. Reutilizar o identificador com outro conteúdo retorna conflito.

A migração aditiva `202611120001_AddFiscalDelayJustifications` cria a tabela
`fiscal_delay_justifications`, com referências à rotina e ao autor, motivo, prazo vigente
e horário. O contexto bloqueia alterações e exclusões desses registros. A auditoria
`fiscal_routine.delay_justified` guarda identificador e prazo. O histórico autorizado
obtém o motivo pelo registro correspondente e renderiza o texto codificado pelo Razor.

A rotina consulta até cinco justificativas recentes. O histórico mantém o limite existente
de cem eventos. A aplicação usa a migração no fluxo normal de inicialização configurado no
Compose. O método `Down` remove a nova tabela. Para corrigir uma implantação com registros
de justificativas, use uma migração adicional que preserve os dados.

`FiscalDelayJustificationTests` verifica as regras de domínio. `OfficeTeamFiscalDelayTests`
cobre o POST com antifalsificação, concorrência e idempotência, autorização, prazo no fuso
do escritório, preservação do planejamento, motivo codificado e imutabilidade.

Para homologar, planeje uma rotina fictícia com prazo para ontem, registre o motivo e
confira autoria e horário. Replaneje e consulte o prazo anterior no histórico.

## Alertas fiscais por prazo

`FiscalDeadlineAlertWorker` consulta rotinas abertas com prazo de hoje ou vencido, usando
o fuso de cada escritório. O recurso começa desligado. Para habilitar no Docker, defina
`FISCAL_DEADLINE_ALERTS_ENABLED=true` no `.env` e recrie o serviço web.

```powershell
docker compose up -d --build web
```

`FiscalDeadlineAlerts:PollIntervalSeconds` tem padrão 60 e aceita de 1 a 3.600 segundos.
`FiscalDeadlineAlerts:BatchSize` tem padrão 100 e aceita de 1 a 100 rotinas por escritório
em cada consulta. As opções são validadas na inicialização.

A seleção considera rotinas abertas com prazo de hoje ou vencido e clientes ativos ou em
onboarding. O destinatário padrão é o responsável habilitado. O processamento usa um escopo por
rotina, adquire a trava da competência e revalida o estado e as permissões. Falhas ficam
no log e as rotinas elegíveis podem ser tentadas novamente no próximo ciclo.

A migração aditiva `202611120002_AddFiscalDeadlineAlerts` inclui competência e prazo opcionais
em `internal_notifications`. O índice parcial único por escritório, destinatário, rotina,
tipo e prazo e o `ON CONFLICT DO NOTHING` garantem idempotência entre réplicas. A leitura
do alerta preserva sua chave. Notificações anteriores continuam com os campos fiscais nulos.

Os avisos usam a listagem autorizada, o painel e o transporte em tempo real existentes.
O link guarda a competência e o título mostra o prazo do alerta. Replanejamento e troca de
responsável podem gerar avisos novos. O escalonamento opcional é descrito abaixo.
O método `Down` exclui os alertas fiscais antes de remover as novas colunas.
Para preservar esses avisos em uma correção de implantação, use uma migração adicional.

Os testes cobrem domínio, seleção e revalidação, data local, concorrência, leitura, novos
prazos, troca de responsável, opções desligadas e execução de um worker habilitado.
Para homologar, use uma rotina fictícia com responsável e prazo de hoje, aguarde o ciclo
e confira o aviso. Repita com prazo para ontem e verifique a navegação até a competência.

## Escalonamento de prazos sem responsável habilitado

A opção `FiscalDeadlineAlerts:EscalateUnassigned` começa desligada. No Compose, habilite
as duas opções no `.env` e recrie o serviço web.

```env
FISCAL_DEADLINE_ALERTS_ENABLED=true
FISCAL_UNASSIGNED_ALERTS_ENABLED=true
```

Uma rotina aberta com prazo de hoje ou vencido pode ser escalada quando seu responsável
está ausente, inativo, com perfil de consulta ou sem acesso de alteração ao cliente.
Administradores ativos do mesmo escritório recebem os avisos. A consulta procura
destinatários que ainda precisam ser notificados, para preservar o processamento dos lotes.

Antes de gravar, o processador reconsulta o responsável sob a trava da competência. Uma
atribuição válida encaminha o aviso ao responsável. Os administradores recebem notificações
individuais na mesma transação e o índice existente evita repetição entre réplicas.
A ativação de um administrador permite criar o aviso para esse destinatário.

A migração `20261112000300_AddFiscalUnassignedAlerts` registra a introdução dos tipos
`FiscalUnassignedDueToday` e `FiscalUnassignedOverdue` e fornece sua reversão. Os tipos
usam as colunas e o índice de alertas da migração anterior. O `Down` remove os avisos
administrativos desses tipos, preservando os alertas do responsável. Use uma migração
adicional para correções que devam preservar todos os avisos.

O teste de reversão resolve o nome do alvo histórico pelo `IMigrationsIdGenerator`
do ambiente. A compatibilidade dos IDs históricos com a seleção convencional por nome
foi integrada pela PR #136, que resolve a issue #135. A nova migração usa um prefixo
de 14 dígitos.

O teste `OfficeTeamUnassignedFiscalAlertTests` cobre destinos, ausência de administradores,
concorrência, novos destinatários, encaminhamento, data local, execução do worker e
reversão da migração. Para homologar, use uma rotina fictícia sem responsável com prazo
para hoje, aguarde o ciclo e confira o aviso com um administrador. Atribua um colaborador
habilitado e confira o alerta direcionado. A entrega foi atualizada para a main após
a integração da PR #132 e da correção de migrações #136.

## Resumo do escritório e integração com a OpenAI

O **Resumo do escritório** fica em `/office-summary` e usa as consultas autorizadas
de mensagens, prazos, solicitações e falhas. A operação local usa apenas os dados do sistema.
A configuração legada `AssistantEnabled` permanece no banco por compatibilidade com o histórico
de migrações.

O cliente interno `OpenAiResponsesClient` está pronto para uma futura funcionalidade.
Ele usa a [Responses API](https://developers.openai.com/api/reference/resources/responses/methods/create)
e fica sem consumidores na aplicação. Configurar o servidor por si só não cria uma tela
nem dispara requisições. Quando houver uma funcionalidade aprovada, ela deve chamar
`GenerateTextAsync` somente após validar a ação do usuário e o conteúdo a enviar.

Nesse momento, configure `OpenAI__Enabled=true`, `OpenAI__Model` e `OpenAI__ApiKey`
somente no servidor. Injete a chave por um gerenciador de segredos ou em variáveis
do ambiente do servidor. O Compose padrão funciona sem esses valores. A chamada usa
`store=false`, limite de saída e tempo limite, sem acesso automático a documentos, cadastros
ou conversas.

## Pesquisa global e sincronização

A porta `ISystemSearchIndex` mantém Application independente do fornecedor. A implementação
`MeilisearchSystemSearchIndex` configura um único índice com filtros obrigatórios por escritório e
cliente. `SearchGlobalHandler` obtém os clientes acessíveis no PostgreSQL antes de consultar o
índice; o filtro não é recebido do navegador.

`AccountingOfficeDbContext` acrescenta uma mensagem em `search_index_outbox` ao salvar `Client`,
`ServiceRequest`, `ClientDocument` ou `BusinessFile`. `SearchIndexWorker` projeta as alterações em
segundo plano, repete falhas com atraso crescente e sincroniza os registros existentes ao iniciar.
O índice contém somente metadados mínimos; originais, comentários e descrições livres ficam fora.
Para `BusinessFile`, `BusinessFileSearchVocabulary` acrescenta somente categoria, sinônimos
operacionais do formato e rótulo de leiaute. SHA-256, achados, chaves fiscais, participantes,
contas, valores e transações não entram nos termos pesquisáveis. Depois de alterar esse
vocabulário, execute a reconstrução completa para atualizar registros já indexados.

Reconstrução manual:

```bash
docker compose run --rm web rebuild-search-index
```

O health check do Meilisearch é informativo e não participa de `/health/ready`: uma falha do motor
de busca não pode retirar as funções contábeis principais do ar.

## Estado dos serviços

A página `/team/service-status` exige membro interno com papel de administrador. Ela
reutiliza as verificações de PostgreSQL e Meilisearch e apresenta somente os rótulos
de estado. A pesquisa desativada é identificada pela configuração e a verificação do
Meilisearch tem um limite de cinco segundos.

`/health/ready` consulta o PostgreSQL. Use esse endereço por fora da sessão se uma
indisponibilidade do banco impedir a autenticação. `/health/live` confirma que o
processo responde. A disponibilidade do Meilisearch é consultada na página administrativa.

Em ambiente local com dados fictícios e pesquisa habilitada, consulte **Equipe → Estado
dos serviços**, pare o Meilisearch com `docker compose stop meilisearch` e selecione
**Verificar novamente**. A pesquisa deve aparecer como **Indisponível** e o banco como
**Disponível**. Depois, execute `docker compose start meilisearch` e verifique novamente.

## Processamento em lote de arquivos

Os dois portais aceitam até 20 arquivos analisáveis por lote, 10 MB por item e 50 MB no total.
O upload persiste cada `BusinessFile` como `Queued`; `BusinessFileProcessingWorker` consulta a fila
no PostgreSQL e processa cada item em um escopo separado. As opções ficam em
`BusinessFileProcessing`. Um advisory lock do PostgreSQL por arquivo coordena o worker, o envio
individual e a reanálise entre réplicas. A trava usa conexão dedicada, é liberada ao final e some
se a conexão for interrompida. O envio individual continua síncrono.

O dashboard considera possível paralisação quando um item permanece 10 minutos em `Queued` ou 30
minutos em `Processing`. Essa projeção é informativa e autorizada por cliente; não torna a aplicação
indisponível, não muda o estado do agregado e não executa retomada automática.

## Medição de cobertura assíncrona

### Organização da persistência

Mapeamentos EF ficam em `Persistence/Configurations`, um `IEntityTypeConfiguration`
por entidade, descobertos pelo contexto. As proteções acrescentáveis ficam em
`Persistence/Protection`, separadas por histórico. O contexto mantém a unidade de trabalho,
outbox e os pontos de validação síncrono/assíncrono. A extração preserva as instruções de
mapeamento e não cria migração. Novas entidades devem seguir essa organização.


### Cenários independentes da equipe

`OfficeScenario` prepara escritório, membro ativado, carteira, contato e solicitação em
um banco reiniciado para cada cenário. Rotina, carteira, resumo do escritório, histórico, checklist,
geração, justificativa, alertas, comunicação e ciclo de acesso têm `Fact` próprios.
Os builders preparam estados de domínio; nenhum cenário executa a verificação de outro
como pré-condição. O fluxo vertical original fica limitado a cadastro, ativação e atribuição.
O CI também executa a geração isoladamente por filtro antes da suíte completa.


O coletor não exclui `CompilerGeneratedAttribute`, pois isso omitia state machines de
métodos assíncronos. O CI usa `--minimum 85 --verify-async` na ferramenta de cobertura.
O verificador exige linhas executadas em métodos centrais de rotinas, alertas e análise
de arquivos, incluindo representações por state machine. Construtores não satisfazem essa
verificação. Os testes da ferramenta usam um projeto próprio na solução.

Os percentuais anteriores à correção são históricos e não representam o mesmo conjunto
de linhas. A meta não é reduzida; lacunas reais devem receber testes após a nova medição.
## Evidências da conferência fiscal

`IFiscalRoutineEvidenceService` mantém os vínculos em tela própria, em
`/clients/{id}/fiscal-routine/evidence?competencia=yyyy-MM`. A página exige `OfficeMember`,
marca a resposta como `no-store` e usa antifalsificação nos POSTs `Record` e `Withdraw`.
Toda consulta e gravação revalida membro ativo, escritório, perfil e atribuição ao cliente.
O download reutiliza o handler de documentos, que revalida o acesso ao documento e à versão.

`FiscalRoutineEvidence` aponta para `ClientDocumentVersion`, sem copiar o arquivo.
No registro, o domínio exige documento fiscal do mesmo escritório, cliente e competência.
Uma versão recebida depois da abertura da página não substitui a versão enviada pelo formulário.
A reclassificação posterior preserva o vínculo, com aviso na consulta.

Cada gravação usa a trava da competência existente. O registro também serializa a chave
da operação antes da rotina; o índice parcial único impede dois vínculos ativos para a
mesma versão e rotina. Repetir a operação original não recria uma evidência retirada.
Um novo registro exige outra operação. Colisão de operação, versão ou autoria retorna
conflito. A retirada é lógica, idempotente e só preenche uma vez autor e horário.

Registros originais, retiradas e versões são preservados contra edição ou exclusão pelo
contexto. O histórico usa `fiscal_routine.evidence_recorded` e
`fiscal_routine.evidence_withdrawn`; a auditoria guarda só competência e IDs, sem título,
nome de arquivo, hash ou conteúdo. A consulta resolve título e número da versão após autorização.
Depois da liberação não são permitidas novas inclusões ou retiradas; reenvios idempotentes
continuam sem alterar dados. O recurso não torna evidências obrigatórias.

A migração `20261114000200_AddFiscalRoutineEvidence` é aditiva. O `Down` remove a tabela
de vínculos e suas retiradas, preservando documentos, versões, rotina e auditoria. Reaplicar
não recupera os vínculos; use uma migração adicional para correções que devam preservá-los.
O CI ensaia essa reversão e reaplicação e a restauração do ambiente Docker.

Para homologar com dados fictícios, registre uma versão, envie outra e confira o download
da versão registrada. Retire a evidência e registre novamente. Libere a rotina e confira
o bloqueio de alterações. Valide o acesso com um usuário de consulta e outro sem atribuição.
A homologação manual permanece pendente. A entrega parte da main e é independente da PR #138.

## Seleção e geração de IDs de migração


`AccountingOfficeDbContext` configura `CompatibleMigrationsIdGenerator` pela interface
pública `IMigrationsIdGenerator` do EF Core. O resolvedor reconhece os IDs históricos
de 12 dígitos e os IDs padrão de 14 dígitos. O nome é extraído após o primeiro sublinhado,
preservando nomes que contêm outros sublinhados.

Para selecionar um alvo no comando `dotnet ef database update` ou em
`IMigrator.MigrateAsync`, use o nome da migração ou seu ID completo. O EF aceita a
seleção sem diferenciar maiúsculas e minúsculas. A escolha de um alvo anterior executa
as operações `Down` das migrações posteriores e exige o plano de cópia e restauração
da implantação. Depois de um ensaio de reversão, aplique as migrações até a versão desejada.

Os novos IDs usam o formato `yyyyMMddHHmmss_Nome`, com horário UTC e proteção contra
repetição em chamadas concorrentes. A compatibilidade preserva os IDs já registrados em
`__EFMigrationsHistory` e é aplicada na criação do contexto, inclusive nos caminhos de
manutenção que criam opções do contexto diretamente.

`CompatibleMigrationsIdGeneratorTests` cobre formatos, nomes e concorrência.
`OfficeTeamMigrationCompatibilityTests` verifica a seleção de todas as migrações da
aplicação, a reversão e a reaplicação por nome e ID, a preservação de um escritório e
a estabilidade do histórico aplicado. A correção está registrada na issue #135.

## Cópia e restauração do ambiente Docker

Use Bash em Linux ou no WSL com integração do Docker Desktop. Execute na raiz do projeto,
com o `.env` preparado, a partir da mesma versão da aplicação usada na origem. Identifique
o nome do projeto Compose com `docker compose ls`. O procedimento usa o `compose.yaml`
do repositório e pressupõe que a aplicação é a única escritora do banco e dos volumes de arquivos.

1. Avise a equipe da indisponibilidade e encerre processos avulsos que escrevam no ambiente.
2. Pare o serviço web e mantenha o PostgreSQL ativo. No exemplo, substitua
   `accounting-office` pelo nome da origem.

   ```bash
   docker compose -p accounting-office stop --timeout 60 web
   bash scripts/compose-backup.sh backup accounting-office .accounting-backups/ensaio-01
   docker compose -p accounting-office start web
   ```

   Execute o último comando também se a cópia falhar, após conferir o erro.
   A pasta de destino deve ser nova. Considere a cópia pronta somente após a mensagem de conclusão
   e a criação do arquivo `SHA256SUMS`.

3. Restaure em um projeto com nome novo, durante um ensaio com dados fictícios.

   ```bash
   bash scripts/compose-backup.sh restore accounting-restore-01 .accounting-backups/ensaio-01
   ```

   A restauração confere a integridade da cópia, recria o PostgreSQL e recupera os volumes de
   documentos e chaves. O serviço web fica parado. Reserve o nome do projeto para essa execução.
   Se a restauração falhar após criar recursos, examine a mensagem e use um novo nome para
   repetir o ensaio.

4. Para conferir a interface, use uma porta local livre e abra `http://localhost:8081` em um
   perfil separado do navegador.

   ```bash
   APP_PORT=127.0.0.1:8081 PASSWORD_RESET_MODE=File WEB_PUSH_ENABLED=false REALTIME_PUBLIC_ORIGIN= \
     docker compose -p accounting-restore-01 up -d web
   ```

   Confira o acesso, uma competência existente e o download de um documento comum e de um
   arquivo fiscal. Reconstrua o índice de pesquisa no destino com
   `docker compose -p accounting-restore-01 run --rm web rebuild-search-index`.
   Ao terminar, encerre o projeto de ensaio com `docker compose -p accounting-restore-01 stop`.

O pacote guarda `database.dump`, `files.tar` e `SHA256SUMS`. Documentos, arquivos fiscais e
chaves de Data Protection preservam o conteúdo e as permissões. O índice do Meilisearch
é reconstruível. O `.env` e a caixa de saída local de recuperação de senha ficam fora da cópia.
Guarde a configuração necessária separadamente. Use somente cópias de origem confiável e
armazenamento protegido e criptografado. Os hashes detectam corrupção acidental.
O CI exercita a cópia e a restauração em projetos descartáveis.

### Cópias diárias e retenção

Para executar uma cópia com pausa e retomada do web, use Bash em Linux ou WSL com integração
do Docker Desktop. O banco deve estar ligado. O diretório é exclusivo do projeto e as cópias
recebem nomes `backup-AAAAMMDDTHHMMSSZ-identificador`.

```bash
bash scripts/compose-backup.sh rotate accounting-office /srv/accounting-backups 7
```

O último argumento é a quantidade de cópias completas a manter, entre 1 e 999, com padrão 7.
O script registra os contêineres web ligados, pausa esses contêineres, cria o pacote em uma
pasta temporária, verifica os hashes e publica a cópia. Em seguida, religa os mesmos
contêineres e aplica a retenção. Contêineres inicialmente desligados continuam desligados.
Comandos web avulsos devem terminar antes da execução. A retenção preserva a nova cópia e
as cópias completas anteriores mais recentes. Pastas manuais, links e pacotes alterados ou
incompletos ficam preservados. Uma falha de cópia ou de retomada impede a retenção.

Para manter o agendador diário ativo, informe o horário local do computador e a retenção.
O exemplo usa 03h e sete cópias.

```bash
bash scripts/compose-backup-schedule.sh accounting-office /srv/accounting-backups 03:00 7
```

Mantenha o processo supervisionado e o computador e o Docker ligados. Em WSL, escolha um
diretório persistente acessível à distribuição, como `/mnt/c/accounting-backups`. O comando
também pode ser executado por um supervisor do ambiente ou por uma tarefa do sistema que
inicie o processo ao ligar o computador. O registro é escrito na saída do processo. A
configuração do agendador no computador depende do ambiente de implantação.

O agendador consulta o relógio a cada 30 segundos e realiza uma tentativa por dia. Se iniciar
após o horário, tenta imediatamente. A data da tentativa fica em
`.last-attempt-PROJETO` no diretório das cópias, inclusive quando há falha. Depois de corrigir
o erro, use `rotate` para repetir a operação. Reiniciar o agendador no mesmo dia preserva
essa marcação. Um agendador adicional para o mesmo projeto é rejeitado.

Os comandos de cópia e restauração compartilham uma trava por projeto em
`${TMPDIR:-/tmp}/accounting-office-backup-locks`. Use o mesmo usuário e diretório temporário
para as operações desse ambiente. Os arquivos `pid` identificam o processo. Interrupções
tratáveis removem a trava, limpam o pacote temporário e tentam religar o web. Após queda
abrupta do computador ou encerramento forçado, confira os processos e o estado do web antes
de remover uma trava remanescente. A trava com sufixo `.schedule` pertence ao agendador.

`tests/compose-backup-schedule-tests.sh` usa Docker e relógio simulados para conferir
concorrência, retenção, falhas, interrupção e retomada do agendamento. O smoke test do Docker
restaura um pacote gerado por `rotate` em um projeto isolado. A homologação no computador
do operador e o armazenamento externo protegido continuam pendentes.

## Endpoints do primeiro fluxo

| Método | Rota | Finalidade |
| --- | --- | --- |
| `POST` | `/api/v1/setup` | criar o primeiro escritório e administrador |
| `POST` | `/api/v1/auth/login` | autenticar e emitir cookie de sessão |
| `POST` | `/api/v1/auth/logout` | encerrar a sessão |
| `GET` | `/api/v1/clients` | listar clientes acessíveis ao usuário |
| `POST` | `/api/v1/clients` | cadastrar cliente, responsável e seis tarefas |
| `GET` | `/api/v1/clients/{id}` | consultar o cliente e seu onboarding |
| `POST` | `/api/v1/clients/{id}/contacts` | adicionar contato interno ao cliente |
| `POST` | `/api/v1/clients/{id}/contacts/{contactId}/portal-invitations` | emitir convite externo de uso único |
| `GET` | `/api/v1/portal/client` | consultar o cliente derivado das claims externas |
| `GET` | `/api/v1/portal/dashboard` | resumir pendências do cliente derivado das claims |
| `GET` | `/api/v1/portal/requests` | listar solicitações do cliente derivado das claims |
| `POST` | `/api/v1/portal/requests` | abrir solicitação como o contato autenticado |
| `POST` | `/api/v1/portal/requests/{requestId}/comments` | comentar como contato autenticado |
| `POST` | `/api/v1/portal/requests/{requestId}/approval-decisions` | aprovar ou rejeitar decisão pendente |
| `POST` | `/api/v1/portal/requests/{requestId}/documents/{documentId}` | vincular documento existente pelo contato |
| `DELETE` | `/api/v1/portal/requests/{requestId}/documents/{documentId}` | desvincular relação criada pelo contato |
| `GET` | `/api/v1/clients/{id}/requests` | listar solicitações após autorização interna |
| `POST` | `/api/v1/clients/{id}/requests/{requestId}/triage` | assumir e triar solicitação |
| `POST` | `/api/v1/clients/{id}/requests/{requestId}/comments` | comentar como membro autorizado |
| `POST` | `/api/v1/clients/{id}/requests/{requestId}/approval-requests` | solicitar aprovação ao cliente |
| `POST` | `/api/v1/clients/{id}/requests/{requestId}/documents/{documentId}` | vincular documento com finalidade |
| `DELETE` | `/api/v1/clients/{id}/requests/{requestId}/documents/{documentId}` | desvincular documento preservando histórico |
| `POST` | `/api/v1/clients/{id}/onboarding/{taskId}/complete` | concluir tarefa idempotentemente |
| `GET` | `/api/v1/clients/{id}/audit` | consultar eventos do cliente |

Exceto setup e login, os endpoints exigem o cookie do ASP.NET Core Identity e a política
`OfficeMember`. Cadastro exige também `CanRegisterClients`. O servidor deriva ator, escritório e
papel das claims; cabeçalhos enviados pelo cliente não escolhem a identidade. O cookie é `HttpOnly`,
`SameSite=Strict`, expira em oito horas e usa `Secure` quando a requisição é HTTPS. O bloqueio ocorre
após cinco falhas por quinze minutos.

As Razor Pages incluem `/setup`, `/account/login`, `/account/forgot-password`,
`/account/reset-password`, `/account/login-mfa`, `/account/login-recovery`, `/clients`,
`/clients/new`, `/clients/{id}`, `/portal/activate`,
`/portal/setup-mfa`, `/portal/security`, `/portal/requests`, `/clients/{id}/requests`,
`/portal/support`, `/clients/{id}/support` e `/portal`.
Formulários usam antiforgery nativo. HTTPS obrigatório, exigência de MFA para toda a
equipe e os demais portões de produção continuam pendentes. Portanto, a
aplicação não pode receber dados reais.

## Autenticação em duas etapas da equipe

`/account/security` exige a política `OfficeMember`. A ativação é individual nesta
entrega. O cadastro exige reautenticação por senha antes de mostrar o QR Code e confirma
o TOTP antes de ativar o segundo fator. O mesmo gerador de QR do portal atende os dois
fluxos. As respostas com chaves ou códigos usam `no-store`.

A página usa o bloqueio do Identity para tentativas inválidas. Ativação e regeneração
serializam as mudanças por identidade no PostgreSQL, gravam o estado, os códigos e a
auditoria na mesma transação e renovam o security stamp. A sessão da confirmação é
atualizada. A auditoria grava somente a ação, a identidade, o escritório e o horário.
O login reutiliza `/account/login-mfa` e `/account/login-recovery`. A API de login retorna
`202` quando precisa do segundo fator. Não há migração.

O teste HTTP em `OfficeMfaFlowTests.cs` verifica ativação, acesso após o desafio, revogação de
sessões, troca da lista de códigos, uso único e auditoria. O teste do portal cobre a
restrição da página à equipe. A exigência geral e a troca de autenticador interno
continuam como etapas de preparação para o piloto.

## Primeiro incremento da v0.2: contatos

`ClientContact` pertence ao agregado `Client`. A inclusão passa por `Client.AddContact`, que
normaliza e valida o e-mail, rejeita duplicidade no cliente e reutiliza a autorização por
escritório, papel e atribuição. `ClientContactAdded` é convertido em auditoria
`client.contact_added` na mesma unidade de trabalho, sem copiar nome, telefone ou e-mail para os
metadados da auditoria.

A migração `202610160002_AddClientContacts` cria `client_contacts` e a restrição única
`(ClientId, Email)`.

## Segundo incremento da v0.2: identidade externa e MFA

`ApplicationUser` distingue `OfficeMember` e `ClientContact`. A identidade externa possui vínculos
imutáveis com escritório, cliente, contato e convite; não possui `TeamMemberId` nem papel interno.
As claims `ClientId` e `ClientContactId` são emitidas no servidor, e a política `ClientPortal`
também exige `PortalAccessEnabled=true`.

O convite usa 32 bytes aleatórios codificados em base64url. Apenas o SHA-256 hexadecimal fica em
`client_portal_invitations`; o token bruto é devolvido uma vez à equipe, expira em 24 horas e é
consumido na ativação. A criação da identidade é idempotente para o mesmo convite pendente, evitando
que uma falha posterior torne a ativação irrecuperável.

Depois de definir a senha, o usuário recebe uma sessão restrita à tela `/portal/setup-mfa`. O
autenticador TOTP do ASP.NET Core Identity é verificado antes de habilitar simultaneamente 2FA e a
claim de acesso ao portal. O login seguinte exige o segundo fator. O handler do portal recebe
cliente e contato exclusivamente das claims e valida novamente o vínculo ativo; não aceita IDs do
navegador.

A migração `202610160003_AddPortalIdentity` cria os convites e torna os vínculos internos/externos
opcionais e mutuamente distinguíveis pelo tipo de usuário. `PortalAuthenticationFlowTests` cobre
convite, ativação, bloqueio antes do MFA, TOTP, acesso ao cliente permitido, bloqueio das rotas do
escritório e impossibilidade de reutilizar o convite.

## Terceiro incremento da v0.2: recuperação e gestão do MFA externo

`/portal/setup-mfa` monta um URI `otpauth://` com emissor, conta, chave, seis dígitos e período de
30 segundos. QRCoder transforma esse URI em PNG na memória; nenhuma chave é enviada para um
serviço de QR Code. A imagem fica embutida como `data:` e a chave manual permanece como alternativa.
As respostas que exibem chave, QR Code ou códigos de recuperação recebem `Cache-Control: no-store`.

`/account/login-recovery` usa `TwoFactorRecoveryCodeSignInAsync`; o ASP.NET Core Identity consome o
código com semântica de uso único. `/portal/security` mostra apenas a quantidade restante. Gerar
novos códigos ou trocar o autenticador exige reautenticação com senha e TOTP atual. A regeneração
revoga os códigos anteriores. A troca desabilita o segundo fator, cria outra chave, remove a
liberação do portal, atualiza o security stamp e redireciona ao novo cadastro. Não existe caminho
para continuar no portal com MFA desativado.

`PortalAuthenticationFlowTests` também cobre o QR local, cabeçalhos de não armazenamento,
regeneração, login de recuperação, rejeição da reutilização e bloqueio durante a troca do
autenticador.

Em 18 de outubro de 2026, o responsável validou manualmente a troca completa: o autenticador
anterior foi rejeitado, o novo passou a ser aceito e um novo conjunto de códigos de recuperação foi
emitido.

## Quarto incremento da v0.2: solicitações

`ServiceRequest` é um agregado separado de `Client`, evitando que uma coleção operacional crescente
aumente a contenção e o custo de carregamento do cadastro. A abertura exige escritório, cliente e
contato ativo já validados pelo caso de uso. O agregado normaliza título e descrição, controla tipo,
prioridade, estado, prazo, responsável e encerramento.

As transições válidas são aplicadas no domínio. A triagem exige membro ativo, pertencente ao mesmo
escritório e diferente de `Viewer`; o caso de uso também exige acesso ao cliente. Na interface atual,
**Assumir e atualizar** atribui a solicitação ao operador autenticado. Reabrir uma resolvida leva a
`InProgress`; reabrir uma cancelada leva a `Open`.

`ServiceRequestActivity` registra abertura e triagem com tipo do ator, ID, estado anterior, estado
atual e instante. Esse histórico aceita ator externo sem enfraquecer a FK de auditoria já existente
para membros internos.

A migração `202610180001_AddServiceRequests` cria `service_requests` e
`service_request_activities`, com índices por cliente, escritório, estado e atualização. O portal
não recebe `clientId`: `CurrentUser.ClientId` e `ClientContactId` vêm das claims e o vínculo ativo é
revalidado. A equipe acessa as rotas pelo cliente e passa novamente pelas regras de atribuição.

## Quinto incremento da v0.2: colaboração e aprovação

Comentários do cliente e da equipe são novas atividades acrescentáveis do agregado, limitadas a
2.000 caracteres e visíveis às duas partes. Solicitações resolvidas ou canceladas ficam somente
para consulta. O ator nunca é recebido no corpo da requisição: a aplicação o deriva das claims e
repete a autorização contra cliente, escritório e solicitação.

A equipe pode criar uma aprovação pendente descrevendo a decisão esperada. O agregado muda para
`WaitingClient` e impede transição para outro estado enquanto a pendência existir. Um contato ativo
do cliente autenticado pode aprovar ou rejeitar uma única vez; a decisão passa a solicitação para
`InProgress` e registra ator, texto opcional e instante. Uma nova rodada de aprovação pode ser
aberta depois da decisão anterior.

A migração `202610180002_AddRequestCollaboration` acrescenta o estado e os instantes da aprovação
à solicitação e o texto opcional às atividades. A proteção do `DbContext` continua rejeitando
alteração ou exclusão de qualquer atividade já persistida.

### Menções estruturadas em comentários

`AddOfficeRequestCommentCommand` aceita um `MentionedTeamMemberId` opcional. A aplicação busca o
destinatário, rejeita o próprio autor e reaplica `Client.EnsureCanView`; assim, somente um membro
ativo do mesmo escritório com acesso ao cliente pode ser selecionado. O identificador é persistido
na atividade acrescentável e uma notificação `ServiceRequestMentioned` é criada na mesma unidade
de trabalho, sem copiar o comentário.

`ListRequestMentionCandidatesHandler` fornece à tela apenas candidatos autorizados. A fábrica de
snapshots remove `MentionedTeamMemberId` de todos os retornos do portal; a interface externa recebe
o comentário visível normalmente, mas não conhece a estrutura interna da equipe. A migração
`202610310001_AddRequestMentions` adiciona a chave estrangeira opcional compatível com o histórico
existente.

## Sexto incremento da v0.2: recuperação de senha

`/account/forgot-password` sempre redireciona para a mesma confirmação, exista ou não uma conta. O
token do provedor de dados do ASP.NET Core Identity é codificado em base64url, expira em 30 minutos
e deixa de ser aceito depois da redefinição. `/account/reset-password` usa antiforgery, não permite
cache e aplica a política central de senha. A alteração renova o `security stamp`; a validação do
cookie em cada requisição encerra as sessões anteriores.

As chaves do Data Protection são persistidas no volume `accounting_keys`, evitando que reiniciar o
contêiner invalide links ainda dentro do prazo. Solicitação e conclusão geram eventos acrescentáveis
em `security_audit_events`, sem armazenar e-mail, senha ou token. A migração
`202610180003_AddPasswordRecoveryAudit` cria essa trilha.

Em desenvolvimento, `PasswordReset:Mode=File` grava a mensagem no volume
`password_reset_outbox`; o link não aparece na interface nem nos logs. Para ler a mensagem mais
recente durante o teste local:

```bash
docker compose exec web sh -lc 'file=$(ls -1t /app/password-reset-outbox/*.txt | head -n 1); cat "$file"'
```

Em homologação ou produção, use `PASSWORD_RESET_MODE=Smtp` e configure
`PASSWORD_RESET_FROM_EMAIL`, `SMTP_HOST`, `SMTP_PORT`, `SMTP_ENABLE_SSL`, `SMTP_USERNAME` e
`SMTP_PASSWORD` fora do repositório. O modo `File` é recusado fora de desenvolvimento e testes.

Se o envio estiver indisponível, o responsável com shell no servidor pode redefinir somente uma
identidade interna e digitar a nova senha sem eco no terminal:

```bash
docker compose exec web dotnet AccountingOffice.Api.dll \
  reset-admin-password --email administrador@example.com
```

O comando recusa contatos externos, aplica a mesma política de senha, zera falhas de acesso,
renova o `security stamp` e grava `identity.password_reset_completed` com canal
`server_command`. Nunca aceite senha por argumento ou variável de ambiente.

`PasswordRecoveryFlowTests` cobre resposta não enumerável, token de uso único, troca efetiva da
senha, rejeição da senha antiga, revogação da sessão e auditoria.

## Sétimo incremento da v0.2: documentos e versões

`ClientDocument` mantém classificação, competência, estado e a referência da versão entregue.
`ClientDocumentVersion` e `ClientDocumentActivity` são acrescentáveis: o `DbContext` rejeita
alteração ou exclusão depois da persistência. Um novo arquivo do escritório cria outra versão em
vez de substituir a anterior.

O fluxo de estado é `Received` → `UnderReview` → `ReadyForDelivery` → `Delivered`. A conclusão da
análise é explícita por `CompleteClientDocumentReviewHandler` e cria a atividade acrescentável
`ReviewCompleted`. `DeliverLatest` recusa documentos que ainda não estejam prontos; uma nova versão
retorna o documento para conferência.

O portal deriva cliente e contato das claims, revalida o contato ativo e mostra somente versões
enviadas pelo próprio cliente ou explicitamente entregues pelo escritório. A área interna repete a
autorização de escritório e atribuição antes de listar, alterar ou baixar. Os endpoints de consulta
de metadados são `GET /api/v1/portal/documents` e
`GET /api/v1/clients/{clientId}/documents`.

`LocalClientDocumentStorage` grava em `/var/lib/accounting-office/documents`, montado no volume
`accounting_documents`. O nome original existe apenas como metadado; a chave física é aleatória.
O adaptador aceita PDF, PNG e JPEG, compara extensão, MIME e assinatura, calcula SHA-256 e aplica
o limite configurável `DOCUMENT_MAX_FILE_SIZE_BYTES`, de 10 MB por padrão.

O armazenamento local serve somente ao desenvolvimento com dados fictícios. Antes do piloto,
substitua-o por armazenamento definitivo com criptografia, varredura antimalware, retenção,
backup e restauração testados. A migração `202610180004_AddClientDocuments` cria documentos,
versões e atividades. `ClientDocumentFlowTests` cobre o fluxo e o isolamento negativo;
`LocalClientDocumentStorageTests` cobre validação e travessia de caminho.

## Oitavo incremento da v0.2: notificações e painel operacional

`InternalNotification` representa uma entrega persistente para um membro da equipe. Ela guarda
somente `OfficeId`, `RecipientId`, `ClientId`, tipo, referência e horários de criação/leitura. O
`InternalNotificationPublisher` cria uma notificação para cada atribuição ativa do cliente dentro
da mesma unidade de trabalho da ação externa.

O painel não mantém uma projeção materializada: `GetOperationsDashboardHandler` consulta em lote
as solicitações e documentos dos clientes retornados por `ListAccessibleAsync`, calcula os
indicadores e limita cada fila a dez itens. Solicitações resolvidas ou canceladas e documentos já
entregues deixam de contar como pendência. O prazo é comparado com a data de São Paulo fornecida
por `IApplicationClock`.

Rotas internas protegidas por `OfficeMember`:

- `GET /api/v1/dashboard` — indicadores, filas e oito notificações recentes;
- `GET /api/v1/notifications?limit=50` — lista individual, limitada entre 1 e 100 itens;
- `POST /api/v1/notifications/{notificationId}/read` — leitura idempotente pelo destinatário;
- `/dashboard` — Razor Page operacional e destino inicial da equipe.

A migração `202610180005_AddInternalNotifications` cria a tabela e os índices por destinatário e
cliente. `InternalNotificationTests` protege a autorização de leitura; os fluxos integrados de
solicitações e documentos verificam publicação, painel, referência e contador não lido. Consulte a
[`ADR 0011`](../decisions/0011-internal-notifications-dashboard.md).

## Nono incremento da v0.2: painel do cliente

`GetPortalDashboardHandler` compõe os casos de uso já existentes de solicitações e documentos. A
composição reaproveita a revalidação do cliente e do contato ativo e produz um modelo somente de
leitura; não foi criada tabela, migração ou cópia materializada dos dados.

O resumo conta solicitações ativas, itens em `WaitingClient`, documentos ainda não entregues e
documentos entregues. A fila mostra até cinco solicitações, priorizando as que aguardam o cliente,
e até cinco documentos, colocando os ainda em tratamento antes dos entregues. Como os documentos
passam por `ListPortalDocumentsHandler`, versões internas que ainda não foram formalmente entregues
continuam ocultas.

As superfícies protegidas por `ClientPortal` são `/portal` e
`GET /api/v1/portal/dashboard`. Ambas derivam `ClientId` e `ClientContactId` exclusivamente das
claims. O fluxo integrado verifica que a projeção retorna somente a solicitação do cliente
autenticado.

## Décimo incremento da v0.2: solicitações e documentos relacionados

`ServiceRequestDocumentLink` representa a relação muitos-para-muitos sem incorporar o arquivo ao
agregado da solicitação. Cada vínculo registra finalidade, tipo e identificador do autor e instante.
A desvinculação preenche os campos correspondentes sem excluir a linha. Um índice parcial impede
dois vínculos ativos para o mesmo par e permite relacioná-lo novamente depois de uma desvinculação.

`ServiceRequestActivity` recebeu `RelatedDocumentId` e os tipos `DocumentLinked` e
`DocumentUnlinked`. Assim, a linha do tempo continua acrescentável e identifica o documento sem
copiar nome, conteúdo ou outros metadados sensíveis. O `DbContext` rejeita exclusão do vínculo,
alteração de um vínculo encerrado e qualquer modificação diferente da primeira desvinculação.

`LinkRequestDocumentHandler` possui caminhos explícitos para portal e escritório. Ambos verificam
cliente e escritório da solicitação e do documento. O portal também revalida o contato ativo e só
permite que ele remova uma relação criada pelo próprio contato. A equipe passa por
`Client.EnsureCanChange` e pode escolher apoio, documento solicitado ou entrega.

As páginas de solicitações carregam os documentos autorizados em lote e as páginas de documentos
carregam as solicitações autorizadas em lote, oferecendo navegação bidirecional sem duplicar o
arquivo. A migração `202610190001_LinkRequestsAndDocuments` cria a relação e a referência histórica.
A decisão de não adotar Event Sourcing completo está na
[`ADR 0012`](../decisions/0012-relational-state-and-append-only-history.md).

`UploadOfficeRequestDocumentHandler` oferece o caminho rápido de entrega pela solicitação. Ele
valida membro, cliente e solicitação, salva o arquivo, cria e entrega o documento e acrescenta o
vínculo `Deliverable` em uma única unidade de trabalho. Uma falha de domínio ou persistência remove
o arquivo físico recém-gravado, evitando documentos órfãos. A página Razor usa esse caso de uso no
handler `UploadDocument`; o vínculo de documentos já cadastrados continua separado.

## Décimo primeiro incremento da v0.2: central segura de atendimento

`SupportConversation` é um agregado separado de `ServiceRequest`: atendimento representa uma
conversa de relacionamento, enquanto solicitação continua representando trabalho operacional com
prioridade, prazo e aprovação. Toda conversa pertence a escritório e cliente, identifica o contato
criador e pode guardar referências opcionais a uma solicitação e a um documento do mesmo cliente.
O conteúdo do documento não é duplicado na conversa.

`SupportConversationEntry` registra abertura, mensagem, encerramento e reabertura em uma linha do
tempo acrescentável. O `DbContext` rejeita alteração ou exclusão dessas entradas. A projeção de
estado usa `WaitingOffice`, `WaitingClient` e `Closed`; a primeira resposta interna reserva
`AssignedToMemberId` para a futura fila de atendimento sem implementar presença ou concorrência
prematuramente.

Os casos de uso do portal derivam cliente e contato das claims, revalidam o contato ativo e
verificam a propriedade das referências relacionadas. Os casos de uso internos passam por
`Client.EnsureCanView` ou `EnsureCanChange`. A migração
`202610260001_AddSecureSupportInbox` cria as tabelas e índices operacionais. Notificações guardam
somente tipo e referência, nunca o texto da mensagem.

`SupportConversationFlowTests` cobre também as negativas entre clientes e escritórios: contato
alheio não lista ou responde a conversa, solicitação de outro cliente não pode ser relacionada e
membro de outro escritório não lista nem adiciona mensagem. A matriz completa e o contrato exigido
para novos módulos ficam em [`docs/security.md`](../security.md).

Esta fatia é deliberadamente assíncrona. SignalR, presença de atendentes, limite de atendimentos
simultâneos, fila automática e métricas ficam para um incremento posterior. A decisão está na
[`ADR 0015`](../decisions/0015-secure-support-before-live-chat.md).

## Qualidade da fundação .NET

```bash
dotnet restore AccountingOffice.slnx
dotnet build AccountingOffice.slnx --configuration Release --no-restore
dotnet test AccountingOffice.slnx --configuration Release --no-build \
  --collect:"XPlat Code Coverage" \
  --settings tests/coverage.runsettings \
  --results-directory TestResults
dotnet run --project tools/AccountingOffice.Coverage -- TestResults --minimum 85
docker build --tag accounting-office:dev .
```

A integração usa PostgreSQL real. Configure `TEST_DATABASE_CONNECTION` antes de executar os testes
fora da CI. O CI publica os arquivos `coverage.cobertura.xml`, apresenta o resumo por camada e
rejeita cobertura global inferior a 85%. A equivalência está registrada em
[`../equivalence-v0.1.md`](../equivalence-v0.1.md).

## Fluxo de contribuição

1. criar issue com critério de aceite;
2. trabalhar em branch curta;
3. atualizar código e testes;
4. avaliar as três trilhas documentais;
5. validar Docker e migrações afetadas;
6. abrir pull request preenchendo o checklist;
7. mesclar com evidências de validação local pertinente ou CI manual aprovado, mantendo cobertura, guard async e Docker/recuperação aplicáveis; ver a política vigente no início deste guia.

## Documentação canônica

- roteiro: [`../roadmap-v1.md`](../roadmap-v1.md);
- política documental: [`../documentation-policy.md`](../documentation-policy.md);
- contexto de IA: [`../ai-context/current-state.md`](../ai-context/current-state.md);
- ADRs: [`../decisions`](../decisions);
- licença: [`../../LICENSE`](../../LICENSE).

## Dependências e licenças

Toda dependência deve ter origem, versão e licença compatíveis registradas. Uma licença de terceiro
não pode ser removida ou substituída pela licença proprietária do produto.

O protótipo Django foi retirado da árvore ativa depois da equivalência funcional da v0.1. Seu
último estado conjunto permanece consultável na branch `archive/django-v0.1-final` e no histórico
Git; nenhuma dependência Python participa da compilação, dos testes ou da execução atuais.

Dependências diretas introduzidas na fundação:

| Dependência | Uso | Licença verificada |
| --- | --- | --- |
| Entity Framework Core | persistência e migrações | MIT |
| ASP.NET Core Identity Entity Framework Core | identidade e sessão | MIT |
| ASP.NET Core MVC Testing | testes HTTP de integração | MIT |
| coverlet.collector | coleta de cobertura .NET | MIT |
| Npgsql EF Core Provider | PostgreSQL | PostgreSQL License |
| QRCoder 1.8.1 | QR Code TOTP gerado localmente | MIT |
| xUnit.net | testes automatizados | Apache-2.0 |
| Microsoft.NET.Test.Sdk | execução de testes | MIT |

## Fechamento da v0.2

Execute o [roteiro de homologação](../validation-v0.2.md) após integrar as menções. A CI e a
homologação manual são evidências distintas. `VerticalFlowTests` cobre também destinatário de outro
escritório, inativo e inexistente, seleção por ator não autorizado e ausência de comentários ou
notificações persistidos após recusas. A fixture histórica de inatividade usa o estado EF;
`OfficeTeamFlowTests` cobre o novo fluxo de desativação pela interface.

## Administração inicial da equipe

`/team` é uma Razor Page protegida por `OfficeMember` e papel Admin, com antiforgery em todos os
POSTs. `IOfficeTeamAdministration` define o contrato na Application; o adaptador
`OfficeTeamAdministration` integra EF Core e Identity na Infrastructure, revalidando administrador
ativo no banco em todas as operações e derivando OfficeId exclusivamente desse membro.

A criação transacional grava membro, identidade sem senha e auditoria. Não existe senha temporária
compartilhada. O link de primeira senha reutiliza o token Identity de redefinição (30 minutos),
codificado em base64url somente na apresentação. A resposta usa no-store e no-referrer; o token
não vai para TempData, auditoria ou banco. Reemissão é permitida somente para identidade interna
ativa sem senha e renova o security stamp para invalidar links anteriores. Depois da ativação,
recuperação permanece no fluxo existente. Não é um convite externo do portal.

`Client.AssignMember` exige administrador e membro ativo do mesmo escritório. A atribuição
existente é idempotente; novas atribuições e auditoria são persistidas juntas. Sem novas tabelas
ou migrações. As atribuições encerradas são preservadas; não há transferência automática de
responsável. O MFA interno continua necessário antes de dados reais.

`OfficeTeamFlowTests` exercita HTTP com antiforgery, primeira senha, reemissão, rejeição do link
anterior/reusado, e-mail duplicado, autorização, isolamento entre escritórios, atribuição repetida
e notificação de menção usando a nova conta.

## Ciclo de vida da equipe

`UpdateAccessAsync` altera TeamMember e ApplicationUser.Role na mesma transação da auditoria.
`RevokeAsync` preenche RevokedAt e preserva a atribuição. Ambas renovam o security stamp;
a validação de cookie a cada requisição invalida as sessões anteriores. Tokens Identity anteriores
também perdem validade. `ActiveOfficeMemberConfirmation`, com RequireConfirmedAccount habilitado,
consulta o membro ativo para novos logins internos: redefinir senha não reativa a conta.
O portal continua com sua política própria de convite e MFA.

Mudanças de acesso obtêm trava PostgreSQL FOR UPDATE na linha do escritório e recarregam ator e
destinatário. A verificação do último administrador considera somente membros ativos com identidade
interna do mesmo escritório e senha definida. A trava serializa rebaixamentos/desativações para
evitar a perda concorrente dos últimos administradores.

O DbContext protege atribuições contra exclusão e alterações históricas, permitindo somente a
primeira revogação. Não há migração nova. A revogação repetida é idempotente; uma reatribuição cria
outra linha. O perfil global determina a permissão de alteração; AccessLevel registra o nível da
atribuição quando criada.

Os testes HTTP verificam logout após mudança, acesso de Consulta, revogação e reatribuição,
desativação mesmo após reset de senha, reativação, promoção e rejeição entre escritórios. Duas
operações concorrentes de rebaixamento deixam exatamente um administrador ativado.

## Ajustes de apresentação após homologação

As views autorizadas de painel, solicitações e atendimento reutilizam `OfficeTimeZoneResolver` com o escritório da identidade. A lista interna de solicitações resolve nomes apenas dentro do escritório do cliente já autorizado, sem alterar a projeção externa ou regras de acesso. Datas sem horário e persistência UTC permanecem iguais. Não há migração.

Aceite manual do responsável registrado em `docs/validation-v0.2.md`, distinguindo relato de observações do agente. Validar a alteração com build Release, testes e Docker na CI.

## Chat ao vivo, sons e aplicativo instalável

A PR #90 implementa a primeira fatia das issues #85–#88: SignalR por snapshots autorizados,
respostas AJAX com recibos transacionais de idempotência, três arquivos de som locais, manifest e
service worker sem cache privado. Web Push é desativado por padrão e usa inscrições protegidas
por Data Protection, cursor durável e revalidação de acesso. A migração
`202611050001_AddBrowserPush` cria as tabelas de inscrições e recibos.

As variáveis opcionais estão em `.env.example` e `compose.yaml`. A estratégia de snapshots,
os limites de carga, as retentativas e as etapas de homologação estão no
[guia do incremento](../live-chat-installation.md). O [plano](../realtime-pwa-plan.md) registra
as diferenças em relação à arquitetura inicialmente proposta e a evolução futura.

Compatibilidade LAN HTTP: `crypto.randomUUID()` exige contexto seguro. `live.js` usa UUID v4
com `crypto.getRandomValues()` quando a API não existe, preservando a mesma chave nos reenvios.
O teste de regressão simula `/portal/support` por IP HTTP sem `randomUUID` e verifica envio,
preservação do rascunho, UUID válido e reutilização da chave após falha de rede.

## Leitura individual do atendimento no portal

`PortalMessageReadService` revalida security stamp, identidade externa, escritório, empresa e
contato ativo. A migração `202611060001_AddPortalMessageReads` cria `portal_message_reads`, com
chave composta `(UserId, EntryId)` e `ReadAt`. Somente respostas do escritório (`MessageAdded`)
são elegíveis; mensagens do próprio cliente e eventos de encerramento não entram no contador.

`POST /portal/support?handler=ReadMessages` usa antiforgery e recebe `conversationId` mais os
`entryIds` apresentados na página (1–200). Todo o lote é autorizado antes de gravar; IDs fora da
conversa são rejeitados sem leitura parcial. `ON CONFLICT DO NOTHING` mantém a primeira leitura
e torna o reenvio idempotente. Nenhum watermark baseado na hora da requisição é usado, portanto
mensagens concorrentes não são incluídas indevidamente.

`LiveState.UnreadMessages` e o hash do estado incorporam a leitura individual. O contador de
pendências e os alertas sonoros/push existentes conservam suas regras. O JavaScript registra a
confirmação sem descartar o rascunho; o formulário Razor também funciona sem JavaScript. Os testes
cobrem confirmação HTTP, antiforgery, reenvio, mensagem concorrente, dois contatos, outra empresa,
escritório incompatível, revogação e falha de rede na interface. Sem nova dependência ou variável
Docker; a migração usa o procedimento habitual.

## Rotina fiscal por competência

A Razor Page `/clients/{id}/fiscal-routine` usa `IFiscalRoutineService` e os controles de
carteira de `Client.EnsureCanView` e `EnsureCanChange`. O domínio define as três etapas
sequenciais da primeira versão do checklist. A consulta abre no mês do fuso do escritório.

A migração `202611060002_AddFiscalRoutines` cria uma linha por escritório, cliente e competência.
A competência usa o primeiro dia do mês. A trava transacional por cliente e mês serializa
início e conclusão em diferentes instâncias. O progresso e o evento de auditoria são gravados
na mesma transação. Repetir uma ação concluída mantém o progresso e o registro original.
Os formulários POST usam antiforgery e validam a competência e a etapa no servidor.


A migração `202611060003_AddFiscalRoutinePlanning` acrescenta prazo e responsável opcionais
às rotinas. O handler `Plan` revalida a carteira do ator e a elegibilidade do responsável
usando a mesma regra de alteração de cliente. O planejamento usa a trava da competência
e registra `fiscal_routine.planned` somente quando os valores mudam. A data de atraso é
comparada ao dia no fuso do escritório. A lista fiscal consulta somente o cliente e
escritório autorizados, filtra categoria e competência e apresenta links para as fichas.


A migração `202611070001_AddFiscalPendingItems` cria pendências por rotina. Abrir, resolver e
concluir etapas compartilham a trava transacional por cliente e competência. O identificador do
formulário torna a abertura idempotente e a resolução conserva a primeira data. A auditoria
registra abertura e resolução com autoria e identificador, sem copiar a descrição do item.
Os handlers revalidam a carteira e o vínculo da pendência à rotina selecionada.

A consulta `/clients/fiscal-routines` reutiliza `IClientRepository.ListAccessibleAsync` e busca
as rotinas do mês apenas para os clientes autorizados. A projeção classifica atraso pelo dia no
fuso do escritório e trata rotinas concluídas como concluídas mesmo com prazo vencido. A
consulta reutiliza as tabelas da rotina fiscal e dispensa migração.

O filtro `responsabilidade` aceita `All`, `Mine` e `Unassigned`. A página aplica o filtro
à projeção autorizada, usando o identificador do membro da sessão para `Mine`.
Os totais são calculados depois desse filtro e antes do filtro de situação.

Com `porPrazo=true`, o parâmetro `competencia=AAAA-MM` seleciona o mês do prazo interno.
O intervalo inclusivo vai do primeiro ao último dia do mês. A consulta aplica o mesmo
escopo de acesso e ordena por prazo. Cada linha conserva a competência da rotina para o link.
Os testes HTTP cobrem duas competências do mesmo cliente, limites do mês e acesso pela carteira.

Com `proximos=true`, a consulta seleciona os prazos de hoje até seis dias adiante no
fuso do escritório. O PostgreSQL filtra o intervalo e a projeção exclui rotinas concluídas.
O teste HTTP fixa o relógio na virada do mês e cobre os dois limites, rotinas concluídas
e visibilidade por carteira e responsável.

A consulta `/clients/{id}/fiscal-routine/history?competencia=AAAA-MM` revalida a carteira e
projeta até 100 eventos da auditoria já gravados para o identificador da rotina da competência.
A interface usa rótulos conhecidos, sem expor o JSON da auditoria. Nomes são obtidos do cadastro
atual da equipe. O histórico reutiliza as tabelas existentes.


A migração `202611080001_AddFiscalChecklistTitles` inicializa os títulos padrão em escritórios
e rotinas existentes. O modelo pertence ao escritório e o início da rotina copia os três
títulos na mesma transação da abertura. A edição exige administrador ativo, serializa as
alterações por escritório e registra `office.fiscal_checklist_updated`. O histórico resolve
cada etapa pelos títulos da rotina em que ocorreu.



### Separação da API e leitura de mensagens

O Program compõe serviços e middleware; os grupos HTTP e a configuração de identidade ficam em Endpoints e Configuration. A API valida o security stamp e traduz a sessão em atores tipados. Os contratos de leitura ficam em Application/Support e as consultas, autorização de carteira e recibos idempotentes em Infrastructure/Support. As implementações revalidam a conta, o escritório e o vínculo ativo; usam IApplicationClock para o horário dos recibos.




## Revisões do modelo de títulos fiscais (#151)

FiscalChecklistRevision é um registro imutável por escritório, numerado sob a mesma trava
transacional fiscal-checklist já usada pela configuração. UpdateAsync grava a revisão e a
auditoria na transação da alteração; salvar os mesmos títulos não cria outra revisão.
A consulta administrativa limita o histórico a 20 itens e aplica o fuso do escritório.

No caminho de compatibilidade, StartIfMissingAsync consulta a revisão mais recente do padrão
e usa seus títulos como snapshot. A geração sem seleção explícita reutiliza esse caminho. A referência ChecklistRevisionId é imutável
após persistência; rotinas anteriores permanecem sem origem registrada. Mapeamento e proteção
ficam em Persistence/Configurations e Persistence/Protection. Não há nova ordem de locks de
escritório/cliente, worker ou mudança nas três etapas da V1.

A migration aditiva 20261114000400_AddFiscalChecklistRevisions não preenche origens antigas.
Down descarta o novo histórico e a referência, preservando títulos, progresso e WorkflowVersion
nas rotinas; o teste de migration cobre reversão/reaplicação com dados existentes.



## Agenda de atendimento (#154)

Appointment é proposta ligada ao cliente/contato/conversa. IAppointmentService separa HTTP e EF.
AppointmentTime converte o datetime-local pelo fuso do escritório e rejeita ambiguidade de DST.
Persistência UTC, 30 minutos, horizonte 90 dias. Consulta limitada a 100 registros recentes/próximos.

AppointmentLocks define ordem pedido → agenda do atendente. ConfirmAsync verifica sobreposição
entre todos os clientes do membro; todo escritor futuro precisa usar o mesmo contrato. Cancelar
não toma a trava da agenda. Leia o [ADR 0018](../decisions/0018-appointment-proposals-and-confirmation.md).

Request fields são imutáveis, confirmação não é transferida por reenvio e cancelamento não reabre.
Configuração e proteção ficam nos componentes próprios. A migration 20261114000500_AddAppointmentRequests
é aditiva; a reversão elimina agendamentos e mantém os módulos anteriores. Os testes exercitam
contextos independentes, autorização, idempotência, revogação, sobreposição e reversão/reaplicação.


A autoria da agenda usa AppointmentActivity, histórico próprio acrescentável, com FKs distintas
para MemberId ou ContactId e exatamente um autor por evento. Não reutiliza audit_events para
atores do portal: essa tabela histórica é vinculada a team_members. Cada pedido tem no máximo
um evento de solicitação, confirmação e cancelamento, protegido contra edição e exclusão.



## Recepção de atendimento (#156)

AppointmentReception.cs concentra as regras de chegada (-10 min até EndsAt), admissão
(StartsAt inclusive, EndsAt exclusivo e após chegada) e encerramento pelo responsável.
Reserva e capacidade continuam usando os estados anteriores. A consulta calcula a situação
com IApplicationClock e prioriza recepções atuais; não persiste presença inferida ou ausência.

IAppointmentReceptionService usa a mesma classe parcial AppointmentService, com lógica em
AppointmentReceptionService.cs. Reutiliza o lock por pedido e os mesmos helpers de autorização;
chegada/admissão revalidam participantes. Encerrar exige responsável ainda autorizado, mas
permite concluir o registro se o contato foi desativado ou a janela expirou. Campos já gravados
e atividades são imutáveis. SQL valida ordem temporal e autoria pelo responsável confirmado.

A migration 20261114000600_AddAppointmentReception amplia o histórico tipado. Down elimina
os três eventos novos e campos da recepção, preservando reserva e eventos anteriores. Testar
reversão/reaplicação com atendimento iniciado/encerrado e outra reserva pendente. A futura mídia
exige autorização própria, revalidada a cada entrada; admissão não substitui controle de sessão.


## Sala integrada de atendimento (#158)

Razor /appointments/{appointmentId}/room atende os dois portais sob a policy AppointmentRoom,
que exige os mesmos identificadores e a habilitação do portal usados nas policies existentes.
IAppointmentRoomAccess centraliza participação e janela; AppointmentRoomAccess.cs é uma parte
de AppointmentService. Só o solicitante e o responsável designado entram. Ambos dependem de
cliente/contato ativos, responsável ativo com carteira e permissão de alteração, conversa do cliente,
admissão e intervalo [StartsAt, EndsAt), sem encerramento. Consultas usam reserva AsNoTracking.

AppointmentRoomReader compõe uma única conversa e os handlers de documentos existentes.
Portal filtra registros sem versões disponíveis; downloads revalidam a sala e as regras de entrega
por documentId/versionId. Não há cópias, novas permissões nem migration neste incremento.

LiveMessageInput aceita AppointmentId opcional. Envios da sala, inclusive fallback Razor, usam
LiveMessageService: transação, lock do agendamento, validação da sala/conversa, lock do recibo,
consulta de idempotência e persistência. O gate ocorre inclusive antes de retornar um recibo já
existente. A ordem é agendamento, depois recibo; Finish usa a mesma trava do agendamento.
Mensagens enviadas pela área comum de suporte mantêm seu funcionamento fora da agenda.

Live.js inclui o agendamento no envio e usa o cliente da sala no stream normal. Uma consulta da
página a cada três segundos, enquanto visível, detecta término/revogação mesmo sem nova revisão
do chat. Atualizar o DOM mantém rascunho/foco e atualiza os documentos; 403/404 remove conteúdo
e oferece retorno à agenda. A validação no servidor independe do temporizador e do JavaScript.

Validar admissão, downloads exatos, versões internas, outra empresa/escritório, troca de conversa,
retries concorrentes, encerramento concorrente, expiração e revogação. Vídeo e compartilhamento
de novas referências ficam em PRs próprias dentro da issue #153.


## Chamada WebRTC da sala (#160)

A mídia usa WebRTC, isolada do chat. IAppointmentVideoMediaAdapter em Application e WebRtcMediaAdapter
em Infrastructure emitem configuração ICE com credenciais TURN REST temporárias (HMAC-SHA1 do
protocolo coturn), nonce opaco e expiração no fim do agendamento. O segredo permanece no servidor.
O transporte usa iceTransportPolicy=relay; não há servidor STUN público embutido, gravação, nova
migration nem persistência de SDP/candidatos.

VideoAuthorization reutiliza MessageReadSession e IAppointmentRoomAccess, validando stamp, habilitação
do portal, identidade atual, escritório, responsável e todos os requisitos da sala. O hub dedicado
/api/video/hub exige AppointmentRoom, valida Origin no middleware e tem limite de 64 KiB por mensagem.
Join, Signal e Heartbeat revalidam acesso. Signal revalida também o destinatário; connectionId é
obtido do servidor, não do corpo enviado pelo usuário. Sinais só podem circular entre os dois
participantes do mesmo agendamento.

VideoRoomRegistry armazena apenas conexões/principais efêmeros, um por lado, com limite total de
64 participantes e limite de sinais por conexão. Não suporta múltiplas réplicas. O worker consulta
a autorização de cada sessão a cada três segundos, inclusive sem heartbeat do navegador, remove
revogados e notifica os clientes. Erros de consulta fecham as sessões que o coordenador acompanha.
Reiniciar a aplicação descarta esse estado e os clientes precisam entrar novamente.

appointment-video.js fica fora de #live-support para sobreviver às atualizações de mensagens e
documentos. Captura exige clique; negociação resolve ofertas simultâneas por papéis polite/impolite,
enfileira ICE recebido antes da descrição e ignora sinais de conexões antigas. O heartbeat é de cinco
segundos. Saída, fechamento da sala, perda do transporte e navegação param todas as trilhas. Falhas
de compartilhamento liberam a captura; sair da chamada não encerra o compromisso. Não há reconexão
silenciosa de dispositivos: o usuário entra novamente.

Consultar [ativação e homologação](../appointment-video-installation.md) e o
[ADR 0019](../decisions/0019-two-party-webrtc-video.md). Testes de negociação usam APIs de mídia
simuladas; o teste WebSocket exercita o hub real e a revogação passiva pelo worker. Esses testes
não comprovam conectividade TURN, áudio/câmera reais ou compatibilidade dos dispositivos.


## Perfil de homologação HTTPS/TURN (#162)

compose.video.yaml é um overlay explícito sobre compose.yaml, para uma instância IPv4 e Compose
>=2.24.4. Caddy 2.11.9-alpine atende HTTPS; coturn 4.19.0-r0 oferece TURN UDP/TCP 3478 com relay
UDP 49160–49259, segredo REST compartilhado, quotas e destinos internos bloqueados. O script
de entrada escreve configuração 600 em tmpfs e não passa o segredo na linha de comando.

OfficeProxyConfiguration registra o IP exato de um proxy conhecido, limite de um salto e simetria
dos headers. UseOfficeProxy roda antes de routing/autenticação; habilitação vem do overlay. O
Compose base continua com ReverseProxy desativado. O overlay remove a porta publicada de web,
limita AllowedHosts e passa Host correto no healthcheck. A sub-rede privada do proxy é configurável.

scripts/video_environment.py prepare cria .env.video protegido, sem sobrescrever e com vídeo false.
check valida o arquivo sem rede. --compose compara a configuração efetiva sem imprimir segredos e
recusa ativação/valores diferentes causados por variáveis exportadas; exige o projeto explícito.
--network verifica DNS IPv4 direto, HTTPS/prontidão, 401 anônimo do hub e TURN autenticado.
scripts/turn_probe.py implementa apenas Allocate/Refresh IPv4 sobre UDP, com credencial de um
minuto, MESSAGE-INTEGRITY e confirmação do IP anunciado/liberação; não transporta mídia.

CI inclui testes Python e testes reais de cookie Secure/headers de proxy, valida o Caddyfile sem
rede e exercita coturn em container descartável, com alocação, liberação e senha incorreta. Isso não
comprova tráfego de mídia, TURN TCP, portas de relay públicas, NAT ou câmera/áudio reais.
O [procedimento operacional](../video-homologation-profile.md) exige servidor/domínio/DNS e
homologação em duas redes antes de ativar. Não foram provisionados recursos ou alterado DNS.


## Perfil de vídeo localhost (#164)

compose.video.local.yaml ativa AppointmentVideo:LocalTesting somente no overlay de desenvolvimento,
com Realtime:PublicOrigin=http://localhost:APP_PORT, Host localhost e publicação apenas em 127.0.0.1.
Não há serviços/certificados adicionais. O Compose base fixa LocalTesting=false; não combinar com
o overlay público. Nenhuma migration.

No modo local, WebRtcMediaAdapter emite ICE servers vazio e iceTransportPolicy=all. A API aceita
LocalTesting apenas em Development e origem canônica loopback HTTP/HTTPS ou IPv4 privado
RFC 1918 com HTTPS. A flag é recusada nos demais ambientes, com HTTP privado e origem pública. O modo padrão continua
exigindo HTTPS, TURN e relay. Todos os gates de identidade, admissão, sinais, janela e encerramento
permanecem compartilhados. A sala informa que a chamada está em teste local.

O teste tests/browser usa Playwright fixado e Chrome instalado, produção appointment-video.js e
RTCPeerConnection/getUserMedia reais com dispositivos simulados. Ele confirma bytes de áudio e
frames decodificados de vídeo entre dois contextos, saída/reentrada e liberação de capturas após
bloqueio. O transporte de sinalização desse harness é determinístico, não o hub de produção.
Um teste WebSocket de integração também verifica o modo local no host Development, admissão,
configuração all sem ICE servers e fechamento no encerramento. Ver docs/local-video-testing.md.


## Vídeo de teste na rede local

compose.https.lan.yaml agora habilita vídeo direto em Development/LocalTesting no HTTPS de IPv4
privado configurado, reutilizando CA e IPs do proxy já validados. LAN_VIDEO_ENABLED=false desliga
somente o vídeo. WebRtcMediaAdapter e os gates da sala permanecem compartilhados; nenhuma migration.
O mesmo teste WebSocket cobre localhost e HTTPS privado, incluindo rejeição de outra Origin.
A matriz de início cobre faixas RFC 1918 e rejeita limites externos, IPv6 não loopback e HTTP LAN.
O padrão público mantém TURN/relay obrigatório. Ver [roteiro Windows/Android](../local-https-testing.md).


## Participantes convidados no atendimento (#170)

IAppointmentParticipantService é implementado no partial AppointmentService. Convites ficam em
appointment_participants, com tipo de ator, aceite/admissão/revogação e índices únicos parciais
para convites ativos. A mesma trava de agendamento serializa convites, capacidade, revogação e
encerramento/envio. Eventos idempotentes e tipados ficam em appointment_participant_activities, com ator de equipe
ou contato do cliente. O audit_events geral tem FK para membro e não é usado para atribuir aceite de contato.

IAppointmentRoomAccess conserva o gate e aceita convidados somente após aceite e admissão
individual. AppointmentRoomContext explicita CanUseVideo/CanManageParticipants. VideoAuthorization
nega convidados: não basta ocultar botão. O vídeo segue 1:1 nesta etapa. Formulários Razor usam
antiforgery e identidade dos claims; não aceitam actorId/clientId escolhidos pelo usuário.

Migration AddAppointmentParticipants é aditiva. Foreign keys compostas no banco validam escopo
por escritório/empresa; proteções EF preservam identidade e marcos salvos. Não há snapshot EF no
fluxo manual de migrations atual. Guia operacional e roteiro: ../appointment-participants.md.

## Organização e acompanhamento do projeto

O [estado operacional](../project-status.md) reúne prioridades, evidências e pendências;
o [roteiro](../roadmap-v1.md) define critérios por versão. O plano mestre #179 liga
as frentes. A #181 detalha o restante da v0.3; #180 registra a revisão de navegação adiada.

Distinguir código em PR, integração na main, homologação e liberação para produção.
Registros históricos de próximos passos não prevalecem sobre a sequência consolidada.
As PRs #178 e #182 foram integradas antes da finalização persistente. Esta organização não modifica
código, schema, versões de dependências, Compose, volumes ou comandos de execução.

Ao iniciar uma fatia, confirmar base e dependências; ao concluir, vincular testes,
aceite e limites à issue e atualizar as três trilhas. Não fechar issues só por haver
implementação parcial. Não repetir aceite integral anterior sem justificativa.
