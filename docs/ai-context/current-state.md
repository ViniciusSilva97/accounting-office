# Estado atual para continuidade

## v0.6 · Diário contábil

O diário registra lançamentos e estornos com comprovante opcional. A consulta combina conta, datas e texto do histórico, e o CSV acompanha o recorte exibido. A homologação consolida esse fluxo sobre a base do Fiscal v0.5 e do DP v0.4.

## v0.6 · Plano de contas

Cada cliente tem seu plano por código, nome e grupo, com contas iniciais opcionais e ativação ou inativação. O plano prepara a seleção de contas nos lançamentos manuais.

## v0.6 · Competência contábil

A revisão pode reunir comprovantes vinculados por versão, com histórico de inclusão e retirada. A lista de documentos da competência apresenta a classificação atual, e o vínculo mantém a versão selecionada na conferência.

A primeira etapa da v0.6 abre uma competência por cliente e mês, consulta documentos contábeis e financeiros, registra o checklist e conserva as pendências resolvidas e a autoria da revisão. Os comprovantes da competência podem ser selecionados nos lançamentos manuais.

## Atendimento pelo escritório

A opção de acesso à área de solicitações permite manter os pedidos sob operação da equipe. Ela controla consulta e ações no portal e na API e preserva a opção independente de abertura.

A opção de reuniões para clientes controla agenda, sala, vídeo e gravações no portal. O bloqueio vale para links diretos e para novas requisições de reprodução. O histórico permanece disponível à equipe autorizada.

O escritório pode pausar conversas e chat para clientes separadamente dos documentos e da abertura de solicitações. A opção abrange o chat da sala, preserva o histórico e mantém as chamadas e a agenda disponíveis conforme as demais permissões.

A área de documentos pode ficar exclusiva à equipe. O portal verifica acesso na consulta e no download, inclusive nas rotas diretas, e mantém os arquivos e vínculos para eventual reativação.

A administração também pode pausar o envio de novos arquivos no portal, incluindo envio individual, lotes e anexos em solicitações. Os clientes mantêm a consulta e o download dos arquivos autorizados.

O administrador pode pausar e reativar a abertura de novas solicitações no portal. O controle também vale para a API e preserva o histórico, os documentos e a abertura de admissões pela equipe.
O Departamento Pessoal mostra a situação do comprovante por vínculo e a contagem de entregas pendentes. O atalho abre o mesmo filtro na lista de solicitações do cliente.

A lista do cliente oferece um filtro de entrega pendente para admissões em andamento com retorno aceito e sem comprovante indicado ou entregue. O filtro considera tanto a entrega no portal quanto o registro de entrega fora do portal, sempre pela versão indicada.

A lista de solicitações do cliente filtra admissões pela origem registrada e mantém o filtro ao atualizar os cartões. Perfis com permissão de edição podem abrir novas admissões pela lista.

A entrega presencial, por mensagem ou por e-mail pode ser registrada para a versão indicada após retorno aceito. O histórico interno preserva as entregas de versões anteriores.

Para admissões abertas pela equipe, o cartão permite registrar decisões recebidas fora do portal com nome de quem comunicou, data, canal e referência opcional. A aplicação exige uma aprovação pendente e guarda os detalhes no histórico interno.

A v0.5 reaproveita a abertura assistida das admissões em **Nova solicitação fiscal**. A equipe registra autoria e canal, usa os vínculos existentes de documentos e registra decisões recebidas fora do portal no histórico. Após a liberação, a rotina permite registrar a apuração feita no sistema externo, com autoria, horário, referência opcional e histórico. A rotina também registra a entrega fora do portal e preserva o vínculo à versão exata da guia. A reconciliação manual recebe CSVs normalizados do escritório e do ERP e produz uma prévia das divergências. A página inclui arquivos fictícios e a homologação completa permanece no roteiro da v0.5.

## Desligamento

O vínculo com retorno aceito recebe o registro do desligamento feito na folha. O sistema preserva a admissão e bloqueia o registro enquanto houver afastamento em aberto ou eventos posteriores ao último dia do vínculo. A homologação completa permanece pendente.

## Afastamentos

A equipe registra início e encerramento do afastamento por vínculo com retorno aceito. O último dia é inclusivo. A abertura e o encerramento guardam autor e horário. A tela é operada pelo escritório e registra as datas do período.

## Planejamento de férias

A agenda de férias apresenta períodos ativos por cliente e mês, com situação e atalho para o vínculo. O mês inicial segue o fuso do escritório, e os limites do período são inclusivos.

O vínculo com retorno aceito permite planejar férias, consultar períodos e cancelar uma previsão com motivo. Períodos ativos do mesmo vínculo não se sobrepõem. O cancelamento mantém o histórico e libera as datas para uma nova previsão. A equipe registra no período a confirmação feita no sistema de folha, com autor, horário e referência opcional. O fluxo de cancelamento de previsões se aplica aos períodos ainda não confirmados.

## Competência mensal da folha

O controle mensal da folha começa em `/clients/{id}/payroll/months`. A equipe abre a competência, registra o processamento externo, resolve pendências e vincula versões de recibos e guias. Depois de registrar o processamento e resolver as pendências, pode fechar o mês. A competência fica disponível para consulta com autor e horário do fechamento. O resumo em **Acompanhar fechamento** lista só as competências abertas, com links para os cartões e indicação de processamento externo, pendências e prontidão.

## Fechamento fiscal da v0.3

Em 03/12/2026, a v0.3 recebeu aceite interno no commit `a4e0cee90ed8a0c81cbea3bf2df8819407ae2de1`. O responsável confirmou a Carteira Fiscal e a recorrência. A construção, a subida da imagem e a restauração isolada passaram no Docker Desktop com Windows. O [registro de homologação](../validation-v0.3.md) acompanha as #181, #195 e #204. A v0.4 de Departamento Pessoal sucedeu essa homologação.

## DP operacional — entrada de admissão (#217)

Em 06/12/2026, o cartão de admissão passou a identificar uma versão de documento como comprovante após retorno aceito. A escolha exige documento já vinculado, registra histórico interno e oferece download pelo fluxo autorizado. O cartão indica a situação de conferência e entrega da versão e abre diretamente o documento no escritório. A homologação usa a [validação dirigida no Docker Desktop](../local-validation.md#validação-dirigida-da-admissão-com-docker-desktop) e a conferência visual com dados fictícios.

Em 05/12/2026, o escritório passou a registrar um vínculo previsto a partir dos dados estruturados do pedido aberto. O operador escolhe entre criar o trabalhador e reutilizar um cadastro do mesmo cliente. O mesmo cartão permite registrar manualmente envio, retorno aceito ou rejeitado e novo envio com trilha interna.

Em 04/12/2026, a conferência interna por item foi acrescentada ao pedido de admissão. Estado e histórico são gravados juntos. O portal cliente mantém orientações, PDF e comunicação pública do pedido. A conferência é independente da triagem e da conclusão. Novas solicitações guardam nome, cargo e data prevista em campos estruturados e a descrição segue disponível nos pedidos antigos.

Primeiro incremento da v0.4, iniciado em paralelo ao aceite fiscal. O formulário dedicado do portal cria uma solicitação `Payroll` com `Kind = PayrollAdmission`. A triagem, o histórico e os vínculos de documentos reutilizam a solicitação. O portal apresenta o checklist informativo e o PDF dentro do pedido. A coluna é opcional e o dado histórico continua sem classificação presumida. Os próximos incrementos podem usar o identificador para acompanhar a conferência por item, o vínculo do trabalhador e retornos externos.

O Departamento Pessoal do cliente reúne trabalhadores e seus vínculos previstos em `/clients/{id}/payroll`, com acesso direto aos pedidos de origem. A lista usa os registros da admissão e serve como ponto de partida para os eventos de DP. A equipe pode combinar um trabalhador com apenas os vínculos que têm comprovante a indicar ou entregar. As ações de previsão de cargo preservam a seleção.

O primeiro evento registrado nessa tela é a previsão de alteração de cargo, disponível para vínculos com retorno aceito. A data e o cargo proposto ficam na trilha interna. Cancelar uma revisão exige motivo e deixa a data disponível para uma nova previsão, preservando o histórico. O cargo da admissão continua como dado de origem. A equipe pode registrar a confirmação do sistema de folha na revisão da previsão, com autor, horário e referência opcional. A revisão confirmada fica no histórico e não aceita cancelamento pelo fluxo de previsões.

Em 27/11/2026, a regressão da #212 sobre a base da PR #211 passou localmente. O resultado é parte da evidência fiscal anterior ao fechamento registrado acima. Preservar os contratos de aplicação e a fronteira transacional de liberação. A PR #205 integrou o SLA e validou a recuperação nativa. A #204 reúne as evidências de Docker e a #195 registra o aceite da recorrência.

Os registros de cada incremento abaixo descrevem sua situação na época da entrega.

## SLA agregado nos indicadores (#210)

Mesma consulta SQL autorizada por competência agora agrega WithoutSla/Tracking/Overdue/Met/
Breached/Cancelled. Só Met+Breached compõem a taxa; sem resultados, base vazia explícita.
Não presumir SLA de rotinas antigas, nem comparar relógio atual com prazo de resultado já gravado.
Parâmetro temporal preserva limite exato na precisão PostgreSQL; mesma amostra alimenta data/hora.
Página mostra segundos e taxa geral independente da paginação. Sem escrita, migração, pacote,
worker ou Docker/mídia/recuperação alterados. Guia fiscal-metrics.md/ADR0034 e validation-v0.3.md.
Teste do responsável previsto para o fim de semana; ainda sem relato/aceite. #204 operacional,
#195 e #181/v0.3 continuam abertos; #180 adiada; CI somente manual.


## Continuidade: SLA atualizado e recuperação nativa (#204/PR #205)

SLA recomposto sobre a main com indicadores; preservar ambos na integração. Recuperação dirigida
passou com PostgreSQL17.11, pg_dump/pg_restore e arquivos reais: quatro estados de SLA, campos e
auditoria idênticos, HTTP/portal, retomada e resultado terminal protegido. Scripts nativos e Docker
usam o mesmo caso; o nativo exige TRX realmente aprovado. Build/publicação e suíte combinada são
evidências locais da PR. Não classificar isso como construção de imagem ou homologação Docker:
esses aceites operacionais permanecem próprios, sem declarar produção/v0.3 concluídas.
Guias native-recovery-validation.md e validation-v0.3.md; ADR0033 registra a separação entre
evidência funcional e implantação. #204 mantém o aceite operacional aberto; #195/homologação,
métricas adicionais e fechamento #181 continuam pendentes. CI somente manual; #180 adiada.


## SLA de liberação fiscal (#204)

Primeiro compromisso opcional por rotina iniciada: data/hora local explícita, fuso/versionamento e
justificativa. IFiscalRoutineSlaService no FiscalRoutineService scoped; mesma FiscalRoutineLock,
autorização sem tracking e reload após espera. OfficeLocalTime recusa DST inválido/ambíguo; POST
confirma fuso atual. Resultado capturado atomicamente ao avançar a liberação final, limite inclusivo,
metas/resultados congelados depois. Cancelado não recebe resultado; sem SLA antigo não inferir horário.
FiscalSlaAudit Before/After/Reason, índice único por versão, proteções sync/async, FKs compostas.
Migration20261123000100 aditiva sem backfill/Down após uso. Guia fiscal-routine-sla.md/ADR0033.
Sem mudar DueDate, obrigações, V1, dependências, recorrência ou Docker. Indicadores, homologação,
#195 e fechamento #181 continuam pendentes; #180 adiada. A PR da #204 registra validação/integração.


## Indicadores de situação fiscal (#208)

Consulta integrada com o SLA da #204/PR #205. Por competência: carteira atual,
rotinas não iniciadas/iniciadas/concluídas/abertas, abertas atrasadas/hoje/sem prazo/sem responsável.
IFiscalMetricsQuery usa LEFT JOIN/GROUP BY PostgreSQL com ator/perfil/carteira no SQL. Só grupos
agregados materializados; totais/distribuição paginada50 vêm da mesma agregação. Dia no fuso,
proporção sobre iniciadas, base vazia explícita. Sem atraso histórico presumido, horas/ranking ou
capacidade disponível. NoStore/escape/filtros; nenhuma escrita, migration ou mudança Docker/mídia.
Guia fiscal-metrics.md/ADR0034; evidências locais na PR vinculada à #208. Imagem não construída neste executor;
recuperação de mídia não alterada. SLA ainda aguarda Docker/recuperação; não integrar por inferência.
Homologação, métricas adicionais e fechamento #181 continuam abertos; #180 segue adiada.


## Política vigente: validação local, Actions manual (#206)

Solicitação explícita do responsável após esgotar a franquia do Actions: retirar gatilhos
push/pull_request e conservar workflow_dispatch opcional. Nenhum teste/job/limiar é removido.
Qualidade por evidência local do commit: build, testes, >=85%, guard async e Docker/recuperação
pertinentes; não condicionar desenvolvimento a consumo pago no GitHub. [Roteiro](../local-validation.md).
Execução manual remota ainda consome franquia/orçamento. GitGuardian/terceiros não são alterados.
A PR #205 integrou o SLA e validou a recuperação nativa. A #204 acompanha imagem e execução em Docker; a #195 acompanha a homologação da recorrência. Esta manutenção não encerra v0.3.


## Dependências fiscais: primeira fatia (#202)

Vínculo manual de competência anterior do mesmo cliente como gate da liberação final. Não muda
V1, títulos, progresso, regras existentes nem calendário de obrigações. FiscalRoutineService scoped
implementa IFiscalRoutineDependencyService. Nonce→FiscalRoutineLock no cadastro, mesma trava em
cancelamento/liberação, autorização vigente sem tracking e reload após espera. Anterior terminal;
futura reabertura exige invalidar/liberar dependentes com contrato próprio. Motivos/auditoria
atômicos, cancelamento sem delete, FKs compostas, proteção sync/async, paginação50/limite20ativo.
Migration20261122000300 aditiva e Down após uso recusado. Guia fiscal-routine-dependencies.md/ADR0032.
Sem herança automática na recorrência, SLA, regras legais ou mudança Docker. Homologação manual,
SLA/indicadores, #195 e fechamento da #181 continuam separados. #180 permanece adiada.


## v0.3 — calendário manual de obrigações (#200)

Primeira fatia: FiscalObligation por cliente/competência, vencimento, responsável opcional e referência
textual. Pending/Completed/Cancelled, edição justificada e reabertura antes de alterar estado encerrado.
IFiscalObligationService: calendario por mês do vencimento, cliente opcional, pendentes/todas e responsável,
autorização SQL antes de paginação50; dia local pelo IApplicationClock. Write revalida ator/carteira após
lock por obrigação; nonce de criação e versão controlam duplicação/conflitos. Registro/AuditEvent atômicos.
Histórico20 por versão (não relógio), Before/After/Reason, preservado; índice parcial de unicidade só para
essa ação/tipo. Migration20261122000200, FKs compostas, criação/competência imutáveis e Down após uso recusado.
Novo/editar exige empresa ativa/onboarding e responsável elegível; transições permitem tratar registros
históricos de empresa inativa conforme carteira. Perfil Consulta lê; portal/outro escritório negados.
Não altera rotina, geração mensal, liberação ou locks existentes. Sem agenda oficial, cálculo legal,
feriados automáticos ou prova de transmissão. Próximas fatias: dependências/SLA, indicadores e homologação
na #181; não fechar v0.3/produção. Guia fiscal-obligation-calendar.md/ADR0031. Docker igual.

## v0.3 — execução mensal opt-in (#198/#195)

Automação implementada por autorização operacional monthly-generation-v1, separada da preparação não
executável e do modo Assisted. Página fiscal-automation: calendário dia1–28/hora/minuto/fuso, limite0–2
meses anteriores, prévia/aceite, pausa/reautorização, histórico20/página e estado global/política/tentativas.
Processor/Engine/Worker: gate globalfalse; claimcommit com tentativa imutável/lease2min; execução em
scope/transação novos; falha técnica em outro scope. Timeout1min, três tentativas, esperas1/5min,
backlog limitado. Uma competência por política/ciclo. Fonte futura não aprovada bloqueia. Revalidar
preparação original, aprovador/autorizador/responsável, cliente/escritório, fuso e controle esperado.
Sucesso atualiza rotina/planejamento/recibo/cursor/política juntos. Falha não gera parcialmente; resposta
perdida pós-commit consulta recibo antes de registrar falha. Locks recorrência→competência→conteúdo.
Recibos FiscalAutomationRun têm executor fiscal-monthly-v1; nenhuma chamada assistida com ID humano.
Histórico fiscal reúne resultados de sistema; LastChangeWasAutomatic identifica autor do avanço,
UpdatedById preserva último humano. Autorizações/tentativas/recibos imutáveis e política sem exclusão;
FKs compostas e Down após uso recusado. Migration20261122000100, sem backfill.
Docker: FISCAL_AUTOMATION_ENABLED=false default; habilitar requer opção explícita e recriarweb, sem
serviço novo. Guia fiscal-monthly-automation.md/ADR0030. #195 fica para homologação manual; depois
calendário/dependências/SLA, indicadores e restante da #181. Não fechar v0.3, vídeo multinstância ou produção.

## v0.3 — preparação da autorização automática (#196/#195)

Primeira fatia administrativa: IFiscalAutomationApprovalService, decisão Approved/Revoked com
sequência única, snapshot/autor humano e motivo; histórico paginado e imutável. Prévia sem escrita,
confirmação expressa, conflitos por versão da regra/última decisão e revalidação da fonte/fuso.
Mudança ou avanço assistido exige nova conferência. Revogação preserva snapshot anterior, mesmo
após pausa. Elegibilidade é diagnóstico atual, sem GET com escrita ou bloqueio durável inferido.
FiscalRecurrenceLock extraído preservando a mesma chave; aprovação toma esse lock antes de
FiscalRoutineLock/conteúdo. Decisão e AuditEvent atômicos. Migration 20261121000100 aditiva,
sem backfill; Down após uso recusado e proteções sync/async. Guias e ADR 0029 explicam limites.
**monthly-preparation-v1 não autoriza execução.** Não consumir Approved/MatchesCurrentConfiguration
como capacidade para worker nem usar ID humano como executor de sistema. Autorização operacional,
calendário/fuso/limites, revisões futuras, retries, identidade de sistema e processor ainda são #195.
Não declarar automação, homologação manual, fechamento da v0.3 ou produção. Docker sem alterações.

## v0.3 — recorrência assistida (#193/#181)

Configuração mensal por cliente, administrador humano, responsável elegível, âncora de família
ou padrão, cursor e versão de controle. Preview não grava; cada execução exige confirmação.
Recibo imutável Created/Existing avança um mês; Blocked guarda falha e exige revisão sem avanço.
Repetir versão/mês retorna recibo existente. Alterar cursor exige motivo. Mode=Assisted é
persistido/imutável e protegido por CHECK: não é autorização para agendamento automático.
FiscalRecurrenceService compartilha contexto/transação com o serviço fiscal concreto/interface.
Lock de recorrência por cliente antes do FiscalRoutineLock e do conteúdo. Rotina/planejamento/
recibo/cursor/auditoria atômicos; falha técnica usa nova requisição/contexto para retry.
Migration 20261119000100_AddFiscalRecurrences aditiva, Down recusado após configuração.
[Guia](../fiscal-recurrence.md), [ADR 0028](../decisions/0028-assisted-fiscal-recurrence.md).
Próxima fatia da #181: consentimento/identidade de sistema e automação da recorrência; depois
calendário/dependências/SLA, indicadores e homologação. Esta entrega não conclui v0.3/produção.
#180 continua adiada; gravações mantêm homologações próprias e #187 permanece futuro.

## v0.3 — seleção e origem fiscal por competência (#191/#181)

Catálogo #189 e seleção explícita #191 implementados. Novos formulários fixam os IDs da prévia:
padrão atual ou revisão do catálogo iniciada até a competência. Confirmar revalida autorização,
escritório e vigência; conflito volta à prévia sem criar. Catálogo continua administrativo;
seleção é permitida à equipe com alteração do cliente. Pesquisa limitada a 50 mais seleção.
Rotina guarda TemplateRevisionId ou ChecklistRevisionId e títulos V1. Novo FK composto e check
impedem vínculo cruzado e duas origens; AfterSaveBehavior.Throw protege origem e títulos.
Migration 20261118000400_AddFiscalRoutineTemplateOrigin aditiva, sem origem retroativa; Down
recusado se utilizada. Métodos antigos seguem padrão para compatibilidade.
No lote: mesmos FiscalRoutineLocks, clientes ordenados, autorizar todos, depois conteúdo
(fiscal-template ou fiscal-checklist) e resolver uma vez. Não inverter ordem nem duplicar chave.
Rotinas existentes são preservadas mesmo ao repetir uma seleção antiga.
[Guia](../fiscal-model-selection.md), [ADR 0027](../decisions/0027-fiscal-model-selection.md).
Recorrência assistida entregue na #193; próxima fatia #181 é automação com autorização própria,
depois calendário/dependências, SLA, indicadores e homologação dirigida. Não declarar v0.3/produção concluídas.
#180 continua adiada; gravações mantêm homologações próprias e #187 segue futuro.

## Conhecimento regulatório — decisão futura (#187)

Direção aceita no [ADR 0025](../decisions/0025-regulatory-knowledge.md): GitHub/revisão,
pacotes imutáveis aprovados, importação no PostgreSQL e avaliação explicável por empresa.
IA pesquisa/propõe; interpretação exige revisão. Sincronização prevista a cada 12 horas
não existe ainda e não significa que fontes foram pesquisadas nesse intervalo.
A primeira entrega futura é prova vertical interna com uma orientação revisada e escopo
limitado, antes de automatizar pesquisa/distribuição ou publicar ao cliente. Não criar coletor
universal, novo motor fiscal, microsserviços ou regra real sem fonte/vigência/casos.
A #181 continua como próximo incremento funcional; #187 será reavaliada na etapa fiscal.
Documento de arquitetura entregue não equivale a recurso implementado.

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

**Data:** 15 de novembro de 2026
**Versão:** `0.2.0-dev` — projeto ativo exclusivamente .NET

## Participantes convidados (#170)

Convites persistidos e tipados, aceite pela própria conta, admissão/revogação pelo responsável.
Até dois convites ativos além de solicitante/atendente. Gerenciar participantes aparece na agenda
confirmada e na sala do responsável; convidados veem Meus convites na própria agenda.
Gate comum mantém empresa/carteira/horário e autoriza chat/documentos depois da admissão.
CanUseVideo/CanManageParticipants são calculados pelo backend: convidados não usam o hub de vídeo
nem encerram/moderam a sala. As evoluções de vídeo em grupo e gravação/histórico estão descritas nas fatias acima.
Migration AddAppointmentParticipants, proteção de histórico e auditoria idempotente; guia em
docs/appointment-participants.md. Não cria conta de portal nem envia email/WhatsApp.

## Vídeo no localhost para teste do responsável (#164)

O responsável escolheu testar no próprio computador. compose.video.local.yaml ativa vídeo direto,
sem domínio, certificado ou TURN, em Development e http://localhost:APP_PORT. A porta é publicada
só em 127.0.0.1, com Host localhost. Cliente e atendente usam sessões distintas no mesmo computador.

AppointmentVideo:LocalTesting=true só passa na API com Development e origem canônica loopback
ou IPv4 privado RFC 1918 com HTTPS;
o adaptador retorna ICE vazio/all. O padrão continua relay/TURN/HTTPS e LocalTesting=false.
Admissão, identidade, isolamento, expiração e revogação não são relaxados. A sala identifica o teste.

CI inclui teste nativo WebRTC no Chrome com dispositivos simulados e sinalização determinística,
além do hub local real em WebSocket e validação de origens/ambiente. A verificação de áudio/vídeo
usa bytes recebidos e frames decodificados. Dispositivos físicos ainda dependem de teste do usuário.

Instruções em docs/local-video-testing.md: atualizar, subir com base + overlay local e abrir
http://localhost:8080. Celular/LAN usa compose.https.lan.yaml com HTTPS confiável e vídeo direto ativado por padrão;
LAN_VIDEO_ENABLED=false permite desligar o vídeo. Certificados e IPs foram validados pelo usuário;
a chamada Windows/Android ainda requer teste físico. Ver docs/local-https-testing.md. Nenhuma migration ou provisionamento.

## Preparação de ambiente de vídeo (#162)

Existe um perfil Compose opcional HTTPS/TURN em compose.video.yaml, com Caddy/coturn fixados,
secret REST protegido e vídeo false por padrão. Não há servidor, domínio ou IP público escolhidos
nesta sessão; nenhum serviço foi provisionado nem chamada real homologada.

OfficeProxyConfiguration habilita forwarded headers somente do IP exato do proxy, com limite
de um salto e simetria. O overlay limita Host, remove publicação direta de web e adapta o healthcheck.
O Compose base mantém ReverseProxy desativado. A primeira configuração é IPv4, uma instância,
TURN UDP/TCP 3478 e relay UDP 49160–49259; não fornece TURN TLS.

scripts/video_environment.py prepare cria .env.video modo 600 e não sobrescreve. check é offline;
--compose valida valores efetivos sem imprimir segredos e exige o projeto explícito. --network
checa DNS/HTTPS/401 e alocação TURN autenticada, integridade, IP anunciado e liberação. Esse
diagnóstico não comprova mídia/câmera ou portas públicas de relay/TCP. CI inclui coturn real e
testes de cookies seguros atrás do proxy; ver docs/video-homologation-profile.md.

Próximo passo depende de servidor/domínio/IPv4 e DNS reais. Preparar ambiente, executar diagnóstico,
habilitar só na homologação e cumprir o roteiro de duas redes/aparelhos antes de produção.
A questão #153 continua aberta, com referência destacada de documento e demais incrementos separados.

## Chamada WebRTC opcional (#160)

A sala tem chamada de duas pessoas, áudio, câmera e compartilhamento de tela. A captura só começa
com ação explícita; uma aba/dispositivo por papel. O chat/documentos atualizam sem desmontar o painel
de vídeo. Sair da chamada libera as capturas e mantém o atendimento; reentrada é explícita.

IAppointmentVideoMediaAdapter emite ICE TURN REST com segredo no servidor, nonce opaco, expiração
no fim do horário e relay obrigatório. VideoAuthorization reutiliza MessageReadSession e o gate da
sala. /api/video/hub é separado do chat; Join, Signal (ambos os pares), Heartbeat e worker periódico
revalidam o acesso. Revogação, expiração ou fim do compromisso retiram participantes. Os clientes
fecham mídia em perda do canal, saída/navegação e evento de bloqueio da sala.

VideoRoomRegistry é efêmero, local a uma instância, limitado a dois papéis por sala e 64 participantes
no total. Não usar múltiplas réplicas com esta implementação. Não há SDP/candidatos no banco nem
gravação de mídia. Sem migration ou fornecedor externo contratado.

Desativado por padrão. Antes de ativar, configurar origem HTTPS e TURN com segredo, seguir
docs/appointment-video-installation.md e homologar duas contas em redes diferentes, dispositivos
reais, falhas/reentrada e revogação. Os testes simulam a mídia do navegador, mas exercitam o hub
WebSocket e a revogação periódica reais. Vídeo em produção ainda não homologado.

Próximos incrementos possíveis da issue #153: referência destacada de versão de documento,
atalhos/resumo de atendimento e presença/transferência, conforme validação do fluxo.

## Sala com chat e documentos (#158)

A sala /appointments/{appointmentId}/room reúne a conversa persistente vinculada e documentos
do cliente com suas permissões originais. Entrar na sala aparece após admissão, somente para
solicitante e atendente designado, durante [StartsAt, EndsAt), sem encerramento. Get, downloads
e envios revalidam participação, contato/cliente, membro/carteira e horário no servidor.

IAppointmentRoomAccess (AppointmentRoomAccess.cs, partial AppointmentService) é o gate comum;
AppointmentRoomReader reutiliza os handlers de documentos e o snapshot da conversa. Nenhuma
versão interna nem documento sem versão disponível aparece no portal. Os downloads mantêm
documentId/versionId e não alteram entrega. Não há migration nova.

Envios da sala usam LiveMessageService com AppointmentId opcional, inclusive no fallback Razor.
A trava do agendamento vem antes do recibo e protege a autorização contra Finish concorrente;
a autorização ocorre antes de retornar um recibo existente. O chat geral continua independente
da janela de agenda. Live.js atualiza conversa/documentos e revalida a sala visível a cada três
segundos, mesmo sem evento do chat; preserva rascunhos e remove o conteúdo após 403/404.

A mídia opcional é descrita acima. Gravação e compartilhamento de novas referências continuam
fora deste incremento. A ativação do vídeo depende de infraestrutura e homologação reais.

## Recepção do escritório virtual (#156)

A agenda da PR #155 está integrada e o CI da main foi aprovado. A PR #157 integrada registra
chegada, admissão e encerramento sem alterar os estados de reserva Pending/Confirmed/Cancelled.
Contato solicitante chega desde 10 minutos antes até o fim do horário confirmado. O responsável
ativo e autorizado admite a partir do início, após a chegada, e encerra o atendimento iniciado.
Não há transferência de responsável nesta etapa.

Portal e agenda mostram a recepção e permitem atualizar a situação por consulta. Recepção atual
é priorizada antes de propostas futuras. As transições estão em IAppointmentReceptionService;
a implementação fica em AppointmentReceptionService.cs, parte da classe AppointmentService,
reutilizando validação de acesso, contexto, relógio e lock por pedido. Não há outra ordem de locks.

ArrivedAt, AdmittedAt/AdmittedById e FinishedAt/FinishedById só podem ser gravados uma vez.
O histórico AppointmentActivity mantém os autores reais e um evento por transição. Cancelar
antes do início fecha uma espera já registrada. Reenvios não reabrem atendimento encerrado.
Janela expirada não é conclusão ou ausência presumida. O responsável ainda pode registrar o
encerramento após o fim do horário; isso não amplia a janela de uma futura sala de mídia.

A migration 20261114000600_AddAppointmentReception é aditiva. Down remove apenas os campos e
os três tipos novos de evento da recepção, preservando agendamentos, responsável e eventos de
solicitação/confirmação/cancelamento, além de chat/documentos/rotinas fiscais.

A sala com chat e documentos autorizados é descrita acima. A admissão registrada não é uma
credencial isolada: o servidor revalida participantes, carteira e janela em cada operação.
A mídia por adaptador segue como próximo incremento. Não há vídeo nesta etapa.

## Escritório virtual — primeira entrega da agenda (#154)

O responsável aprovou avançar no atendimento virtual da issue #153 em 14/11/2026.
A primeira entrega é solicitação de horário ligada à conversa existente; não há sala de vídeo
ou novos canais externos nesta etapa. Após a agenda virão recepção e sala integrada com chat,
documentos autorizados e mídia por adaptador próprio.

Portal: /portal/appointments. Equipe: /appointments. Contato ativo propõe 30 minutos nos próximos
90 dias, no fuso do escritório; o pedido não reserva capacidade. Membro ativo com permissão de
alteração confirma para si. Confirmação bloqueia intervalos sobrepostos do mesmo atendente em
qualquer cliente. Cancelamento é lógico: pelo solicitante no portal ou pela equipe autorizada.
Para remarcar, cancelar e solicitar outro horário. Horários já iniciados não podem ser cancelados
por esse fluxo. Somente datas futuras podem ser confirmadas. Não há fechamento automático.

As consultas priorizam próximos horários ativos e limitam a 100 registros desde sete dias atrás.
A abertura da conversa reusa o histórico e os documentos já relacionados; o novo compromisso
não amplia acesso a documentos. Assuntos continuam codificados pelo Razor. A identidade vem das
claims, e o serviço revalida carteira, escritório e contato. Auditoria não copia assunto/mensagens.

Contrato de concorrência e limites: ADR 0018. Mapeamento e proteção separados; request fields e
confirmação preservados, sem exclusão física. Trava por pedido antes da trava da agenda do membro.
Reenvios são idempotentes. Datas ambíguas/inexistentes são rejeitadas na conversão para UTC.
A migration 20261114000500_AddAppointmentRequests é aditiva; Down descarta novos agendamentos,
mas preserva conversas, documentos, auditoria e rotinas fiscais.

O CI automatizado não é aceite manual das novas telas. A homologação dirigida deve confirmar
pedido pelo portal, confirmação pela equipe, horário ocupado, cancelamento e navegação no celular.

## Continuidade após revisão de arquitetura — 14/11/2026

### Prioridade operacional consolidada — 16/11/2026

Consultar [estado operacional](../project-status.md) e plano mestre #179 antes de escolher
uma nova fatia. PRs #178 e #182 integradas. A finalização persistente está descrita acima;
o histórico/reprodução #173 está implementado nesta fatia. Próximo aceite: homologação operacional
do ambiente real da #173; homologação #172/#171 e retomada da v0.3 na #181.
A revisão geral de navegação/abas foi adiada explicitamente pelo responsável para #180.
Vinicius confirmou uma gravação específica com job Ready, uma tentativa e Failure=None.
Isso comprova o processamento relatado; player/áudios/avanço ainda precisam de homologação.
AwaitingValidation é o recibo imutável, não o resultado separado da finalização.

Seções datadas e listas de próximos incrementos mais antigas são registros de evolução;
não executar novamente PRs integradas nem tratar homologação anterior como pendente.
A revisão de isolamento da #5 foi concluída em 27/11/2026. Consulte a matriz em security.md e o aceite funcional em validation-v0.2.md. Documentação não altera versão do binário
nem libera produção. Atualizar este acompanhamento ao integrar/homologar cada fatia.


As PRs de manutenção #142 → #144 → #146 → #148 → #150 foram integradas à main.
O CI após a integração também foi aprovado. As convenções abaixo valem para novos incrementos.

- #142: cobertura inclui corpos async e verifica a execução de métodos representativos; há teste HTTP de upload, classificação, revisão, entrega e versões. O limite continua em 85%.
- #144: os cenários fiscais, resumo do escritório, comunicação e ciclo de acesso têm testes independentes e dados de preparação próprios. A geração também roda isoladamente no CI.
- #146: mapeamentos em Infrastructure/Persistence/Configurations; proteções de histórico em Persistence/Protection. O DbContext coordena persistência e outbox.
- #148: API/Endpoints agrupa rotas, Configuration reúne políticas de identidade e Security valida sessões. Contratos de leitura estão em Application/Support; consultas e recibos em Infrastructure/Support.
- #150: cada rotina fiscal preserva WorkflowVersion, TotalSteps e StepOrder, além dos títulos já copiados. A V1 mantém os IDs 0, 1 e 2. Tela, progresso e alertas usam o snapshot; o banco rejeita redefinições da V1.
- FiscalRoutineLock preserva uma única chave transacional para operações fiscais e alertas. Novos escritores precisam usar o mesmo contrato.
- O ADR de visualizações semânticas é o 0017; o 0014 continua reservado à pesquisa Meilisearch.

Na retomada da v0.3 pela #181, modelos e recorrência exigem nova definição versionada e migração explícita,
sem alterar snapshots antigos. Não usar Enum.GetValues ou a posição numérica de um enum para
interpretar progresso histórico. As PRs #138 (revisor) e #140 (evidências) foram integradas à main
em 14/11/2026, preservando o snapshot e reutilizando o bloqueio centralizado.

Os tópicos abaixo registram a evolução do projeto; esta seção prevalece sobre sequências de PRs
antigas e percentuais históricos. Consultar o plano vigente e os checks do commit antes de avançar.

## Arquivos de ponto — decisão de 28 de outubro de 2026

- AFD 004 possui leitura fixa, CRC, NSR, trailer e visualização mascarada.
- AEJ 002 possui leitura delimitada, trailer, referências cruzadas e visualização de jornada.
- originais permanecem imutáveis e são analisados somente depois da autorização por cliente;
- a aplicação destaca marcações sensíveis, mas não presume fraude ou irregularidade;
- não há cálculo de jornada, hora extra, adicional noturno ou folha nesta etapa;
- assinatura CAdES/P7S é apenas declarada, nunca considerada validada;
- uso com dados reais continua bloqueado até os portões de segurança e o piloto.

## Arquivos financeiros — decisão de 28 de outubro de 2026

- OFX 1.x SGML e OFX 2.x XML possuem leitura de extratos bancários e de cartão;
- DTD, entidades externas, arquivos grandes e quantidades excessivas são bloqueados;
- conta e identificadores aparecem mascarados e lançamentos não entram na pesquisa;
- totais e saldos são somente os valores declarados no arquivo;
- não há conciliação, classificação contábil, correção ou conexão bancária nesta etapa.
- CNAB 240 possui leitura estrutural de remessa e retorno, com conferência de registros, lotes,
  sequências e trailers;
- retorno de cobrança possui leitura inicial dos pares T/U, movimento, datas e valores declarados;
- remessa de cobrança possui leitura inicial dos pares P/Q, movimento, vencimento, valor nominal e
  pagador declarado;
- identificadores CNAB, de títulos e pagadores são mascarados; demais segmentos específicos ainda
  não são interpretados;
- não há transmissão, confirmação de aceite/liquidação ou regras particulares de banco nesta etapa.

## Pesquisa global — decisão de 23 de outubro de 2026

- Meilisearch é o índice secundário reconstruível; PostgreSQL continua sendo a fonte oficial.
- A busca cobre cliente, solicitação, documento versionado e arquivo empresarial.
- Toda consulta passa pelo backend e inclui `OfficeId` e a lista de `ClientId` autorizados.
- A porta do Meilisearch não é publicada; chave mestra nunca vai para o navegador.
- Originais, comentários, descrições livres, senhas, MFA e tokens não entram no índice.
- arquivos usam vocabulário predefinido por formato; SHA-256, achados, identificadores, contas,
  valores e transações não entram nos termos pesquisáveis;
- A sincronização usa outbox transacional e worker com repetição; falha degrada apenas a pesquisa.
- O índice pode ser reconstruído com `rebuild-search-index`.
- ADR normativa: `docs/decisions/0014-meilisearch-secondary-index.md`.

A página **Equipe → Estado dos serviços** reutiliza os health checks de PostgreSQL e
Meilisearch. Apenas administradores internos podem consultar a página. Ela expõe
rótulos fixos e diferencia pesquisa desativada de indisponível. O health check de
prontidão do Docker continua restrito ao PostgreSQL.

## Decisão central

O projeto é a central operacional do escritório contábil virtual. A plataforma ativa é somente
.NET 10 LTS, ASP.NET Core, Entity Framework Core e PostgreSQL. O protótipo Django foi removido da
árvore principal após a equivalência funcional da v0.1; seu último estado permanece preservado na
branch `archive/django-v0.1-final` e no histórico Git.

Continuamos integration-first: não devemos construir agora motores oficiais de contabilidade,
folha ou fiscal. Esses processos serão executados por sistemas brasileiros especializados e
integrados à nossa plataforma.

## Implementado na fundação .NET

- solução .NET 10 separada em Domain, Application, Infrastructure e Api;
- objetos e regras de escritório, equipe, cliente, atribuição e onboarding;
- seis tarefas padrão e ativação após todas as obrigatórias;
- autorização por escritório, papel e atribuição;
- eventos de domínio convertidos em auditoria na mesma unidade de trabalho;
- proteção contra alteração e exclusão de auditoria pelo `DbContext`;
- EF Core, PostgreSQL e migração inicial;
- ASP.NET Core Identity vinculado ao membro da equipe;
- sessão por cookie, lockout e claims de membro, escritório e papel;
- políticas `OfficeMember` e `CanRegisterClients`;
- endpoints de setup, login, logout, lista, cadastro, consulta, conclusão e auditoria;
- Razor Pages para setup, login, lista, cadastro, detalhe e onboarding;
- health checks `live` e `ready`;
- Dockerfile multi-stage, usuário sem privilégios e Compose;
- testes de domínio e integração com PostgreSQL;
- testes de arquitetura que protegem as dependências entre camadas;
- fluxo HTTP completo, incluindo formulários Razor com antiforgery, ativação e auditoria;
- cobertura consolidada com métodos async incluídos e bloqueio mínimo de 85%; o percentual por commit fica no CI;
- CI com compilação, testes .NET e construção da imagem Docker;
- ferramenta .NET própria para consolidar a cobertura, sem dependência Python.

## Primeiro incremento da v0.2

- contatos internos vinculados ao agregado `Client`;
- papéis de contato: titular, financeiro, recursos humanos, operacional e outro;
- e-mail normalizado e único dentro de cada cliente;
- autorização reaproveitada por escritório, papel e atribuição;
- evento `ClientContactAdded` e auditoria `client.contact_added` sem PII nos metadados;
- persistência EF Core e migração `202610160002_AddClientContacts`;
- endpoint `POST /api/v1/clients/{id}/contacts` e formulário na página do cliente;
- testes de domínio e ampliação do fluxo HTTP integrado;
- contatos permanecem separados das identidades e podem existir sem acesso externo.

## Segundo incremento da v0.2

- `ApplicationUser` diferencia membro interno e contato externo;
- convite aleatório de 32 bytes, apenas hash SHA-256 persistido, validade de 24 horas e uso único;
- identidade externa vinculada a escritório, cliente, contato e convite;
- sessão pendente sem acesso ao portal até validar TOTP;
- MFA obrigatório para toda identidade externa e códigos de recuperação emitidos na ativação;
- política `ClientPortal` exige tipo externo, acesso habilitado e claims de cliente/contato;
- consulta do portal deriva os IDs somente das claims e revalida o contato ativo;
- rotas e navegação internas permanecem exclusivas de `OfficeMember`;
- migração `202610160003_AddPortalIdentity`, Razor Pages e endpoints correspondentes;
- testes de domínio e fluxo HTTP cobrem uso único, MFA e isolamento do portal básico.

O fluxo completo de convite, senha, cadastro no autenticador e entrada no portal foi validado
manualmente no Docker em 16 de outubro de 2026 pelo responsável do projeto.

## Terceiro incremento da v0.2

- QR Code TOTP gerado localmente pela aplicação, sem serviço externo, com chave manual de reserva;
- resposta do cadastro marcada como `no-store` por conter segredo do autenticador;
- login por código de recuperação de uso único;
- área do portal que informa a quantidade de códigos ainda disponíveis;
- regeneração revoga os códigos antigos e exibe oito novos uma única vez;
- troca do autenticador exige senha e TOTP atual, renova o security stamp e bloqueia o portal até a
  confirmação da nova chave;
- teste integrado cobre QR, recuperação, rejeição de reuso, regeneração e troca segura.
- CI aprovada com 22 testes .NET, 93,1% de cobertura, 13 testes Django e construção da imagem Docker.

Em 18 de outubro de 2026, o responsável validou manualmente os caminhos adicionais: recuperação e
regeneração de códigos, troca do autenticador, rejeição do autenticador anterior e aceitação do
novo. A pendência manual de MFA foi encerrada.

## Quarto incremento da v0.2

- agregado `ServiceRequest` separado do cadastro de cliente;
- tipos geral, documento, fiscal, contábil e folha de pagamento;
- prioridade, estado, prazo, responsável, encerramento e transições controladas no domínio;
- histórico imutável de abertura e triagem com ator interno ou contato externo;
- portal para abrir e acompanhar solicitações sem receber `clientId` do navegador;
- tela interna por cliente para assumir e triar as demandas;
- endpoints equivalentes para integração e nova migração PostgreSQL;
- testes de domínio e ampliação do fluxo integrado para criação, isolamento e triagem.
- CI aprovada com 26 testes .NET, 88,5% de cobertura, 13 testes Django e construção da imagem
  Docker.

O fluxo de abertura, triagem e alteração de prazo também foi validado manualmente no Docker em 18
de outubro de 2026.

## Quinto incremento da v0.2

- comentários visíveis ao cliente e à equipe, limitados a 2.000 caracteres;
- autoria derivada da sessão e revalidação de cliente, contato, escritório e atribuição;
- pedido formal de aprovação pela equipe, levando a solicitação para `WaitingClient`;
- aprovação ou rejeição única por contato ativo do cliente;
- bloqueio de encerramento ou mudança de estado enquanto houver aprovação pendente;
- decisões e comentários no histórico acrescentável protegido pelo `DbContext`;
- migração `202610180002_AddRequestCollaboration`, endpoints e formulários Razor correspondentes;
- teste integrado ampliado para comentários, isolamento negativo, pedido e decisão de aprovação.
- CI aprovada com 28 testes .NET, 87,2% de cobertura, 13 testes Django e construção da imagem
  Docker.

## Sexto incremento da v0.2

- link **Esqueci minha senha** disponível para membros internos e contatos externos;
- resposta idêntica para e-mail cadastrado ou desconhecido, evitando enumeração;
- token do ASP.NET Core Identity válido por 30 minutos, de uso único após redefinição;
- nova senha invalida sessões anteriores por renovação e validação imediata do `security stamp`;
- Data Protection persistido em volume Docker para sobreviver à reinicialização do contêiner;
- entrega em arquivo protegido somente no desenvolvimento e SMTP configurável no servidor;
- comando interativo `reset-admin-password` restrito a identidades internas e ao shell do servidor;
- trilha acrescentável `security_audit_events`, sem senha, e-mail ou token nos metadados;
- migração `202610180003_AddPasswordRecoveryAudit` e teste integrado do fluxo completo.
- CI aprovada com 31 testes .NET, 86,8% de cobertura, 13 testes Django e construção da imagem
  Docker.

O fluxo local de recuperação de senha foi validado manualmente em 18 de outubro de 2026. No modo
de desenvolvimento, a mensagem foi lida corretamente no volume `password_reset_outbox`; o envio
SMTP real permanece para a configuração do servidor.

## Sétimo incremento da v0.2

- agregado `ClientDocument` com classificação, competência, estado e entrega explícita;
- versões de arquivo e atividades acrescentáveis, protegidas contra alteração ou exclusão;
- envio pelo portal com cliente e contato derivados somente das claims;
- área interna para classificar, adicionar versão e entregar o arquivo mais recente;
- portal mostra arquivos do cliente e apenas versões do escritório formalmente entregues;
- downloads revalidam escritório, atribuição, cliente, contato ativo e versão autorizada;
- adaptador local por contrato, volume Docker próprio e chaves físicas aleatórias;
- PDF, PNG e JPEG validados por extensão, MIME e assinatura, com limite padrão de 10 MB;
- migração `202610180004_AddClientDocuments`, testes de domínio, persistência, armazenamento e
  isolamento negativo entre clientes;
- documentação de usuário, desenvolvedor, IA, segurança, roadmap e ADR atualizada.
- CI aprovada com 39 testes .NET, 86,1% de cobertura, 13 testes Django e construção da imagem
  Docker.

O fluxo de documentos foi validado manualmente no Docker em 18 de outubro de 2026: upload,
classificação, alteração de competência, nova versão, entrega e download funcionaram como
esperado.

## Oitavo incremento da v0.2

- painel operacional interno em `/dashboard`, agora destino inicial da equipe autenticada;
- indicadores de notificações não lidas, solicitações ativas, atrasadas, aguardando cliente e
  documentos ainda não entregues;
- filas priorizadas de solicitações e documentos limitadas aos clientes acessíveis ao usuário;
- notificações persistentes por membro atribuído quando o cliente abre solicitação, comenta,
  responde uma aprovação ou envia documento;
- leitura individual e idempotente, autorizada somente ao destinatário ativo do mesmo escritório;
- persistência guarda tipo e identificadores de referência, sem copiar comentário, descrição ou
  nome de arquivo para a notificação;
- endpoints `GET /api/v1/dashboard`, `GET /api/v1/notifications` e
  `POST /api/v1/notifications/{notificationId}/read`;
- migração `202610180005_AddInternalNotifications` e testes de domínio e integração ampliados.
- CI aprovada com 43 testes .NET, 85,1% de cobertura e construção da imagem Docker.
- documentos agora exigem **Concluir análise** (`ReadyForDelivery`) antes da entrega; a transição
  gera histórico e uma nova versão retorna o fluxo para conferência.

Validação manual aprovada pelo responsável; evidência consolidada em `docs/validation-v0.2.md`.

## Nono incremento da v0.2

- painel inicial do cliente com solicitações ativas e itens aguardando sua resposta;
- contadores de documentos em tratamento e já entregues;
- listas limitadas a cinco solicitações e cinco documentos, ordenadas por atenção e atualização;
- atalhos para abrir solicitação, enviar documento e administrar a segurança;
- projeção composta sobre os handlers existentes, sem nova persistência ou migração;
- endpoint `GET /api/v1/portal/dashboard` protegido por `ClientPortal`;
- cliente e contato sempre derivados das claims e revalidados pelos casos de uso reutilizados.
- CI aprovada com 44 testes .NET, 85,2% de cobertura e construção da imagem Docker.

Validação manual aprovada pelo responsável; evidência consolidada em `docs/validation-v0.2.md`.

## Décimo incremento da v0.2

- relação muitos-para-muitos entre solicitações e documentos do mesmo cliente e escritório;
- finalidades de apoio, documento solicitado e entrega do escritório;
- vínculo e desvínculo lógico com autoria e horário preservados;
- eventos `DocumentLinked` e `DocumentUnlinked` na linha do tempo da solicitação;
- cliente só remove relações criadas pelo próprio contato; equipe autorizada administra todas;
- navegação bidirecional entre as páginas de solicitações e documentos;
- envio rápido do escritório cria, entrega e vincula um novo documento pela própria solicitação;
- notificação interna quando o cliente relaciona um documento existente;
- índice parcial impede duplicidade ativa e permite relacionar novamente após desvinculação;
- migração `202610190001_LinkRequestsAndDocuments` e proteção do histórico no `DbContext`;
- ADR 0012 mantém PostgreSQL/EF Core como fonte de verdade e rejeita Event Sourcing completo por
  não oferecer benefício proporcional à complexidade atual.
- CI aprovada com 46 testes .NET, 89,8% de cobertura e construção da imagem Docker.

A validação manual deve cobrir o envio rápido pelo escritório, download imediato pelo cliente,
vínculo pelo cliente, finalidades usadas pelo escritório, desvinculação sem apagar o documento,
histórico preservado e rejeição entre clientes diferentes.

## Central de arquivos e primeira leitura de NF-e/NFC-e

- a PR #22 entregou original imutável, SHA-256, idempotência, adaptadores versionados, achados e
  armazenamento local isolado;
- a PR #24 unificou o envio e o histórico de documentos e arquivos nos painéis do escritório e do
  cliente;
- reenvio do mesmo conteúdo preserva o registro original e informa explicitamente a duplicidade;
- a issue #25 introduz `NFeXmlBusinessFileHandler` com prioridade sobre o XML genérico;
- NF-e/NFC-e são reconhecidas pelo namespace oficial, raiz e modelo, sem confiar na extensão;
- leiaute 4.00 recebe metadados operacionais com chave, participantes e protocolo mascarados;
- DTD e entidades externas continuam proibidos;
- a issue #40 evolui o adaptador para 1.1.0 e valida o elemento `NFe` 4.00 com os XSDs locais do
  pacote oficial `PL_010f_v1.04`, inclusive quando envolvido por `nfeProc`;
- a issue #42 evolui o adaptador para 1.2.0 e introduz catálogo central para selecionar um único
  pacote ativo por tipo de documento e leiaute, preservando pacotes legados;
- o resolvedor aceita somente recursos incorporados; DTD, arquivos externos e rede permanecem
  proibidos, e mensagens brutas de erro não são persistidas;
- assinatura criptográfica, regras fiscais, consulta à SEFAZ, validade fiscal e correção
  automática permanecem fora desta fatia;
- a amostra `samples/business-files/sample-nfe-4.00.xml` é totalmente fictícia;
- o teste manual confirmou detecção, leiaute, achados mascarados e idempotência;
- horários dos dois painéis usam o fuso configurado do escritório, independentemente do UTC do
  contêiner; códigos técnicos recebem rótulos de apresentação e a emissão é formatada para leitura;
- a issue #27 acrescenta reanálise manual pela equipe usando o original armazenado;
- cada execução gera nova análise e novos achados, mantendo as anteriores disponíveis nos dois
  painéis; o portal permanece somente para consulta.
- a PR #29 separa análise persistida de visualização semântica efêmera e entrega NF-e/NFC-e;
- a issue #34 reutiliza o contrato para eventos de NF-e, começando por cancelamento;
- a issue #36 adiciona NFS-e de padrão nacional 1.00/1.01, sem assumir compatibilidade com
  leiautes municipais;
- a issue #46 valida NFS-e nacional 1.01 com o pacote oficial local
  `NFSe-ESQUEMAS_XSD-v1.01-20260209`; o leiaute 1.00 permanece reconhecido, mas sem pacote ativo;
- a issue #48 persiste somente hashes de referências fiscais e projeta relações bidirecionais
  entre NF-e/NFC-e e eventos dentro do mesmo escritório e cliente;
- a issue #50 inicia CT-e modelo 57 no leiaute 4.00, com XSD geral local do pacote
  `PL_CTe_400_NT2026.004_RTC_1.00`, chave por hash e visualização operacional imprimível;
- a issue #52 inicia MDF-e modelo 58 no leiaute 3.00, com XSD geral local do pacote
  `PL_MDFe_300b_NT012025_1.03`, chave por hash e visualização operacional imprimível;
- a issue #54 inicia AFD de controle de ponto no leiaute 004, com parser fixo limitado, CRC-16,
  ordem do NSR, trailer, dados pessoais mascarados e visualização operacional;
- os três visualizadores compartilham as mesmas páginas autorizadas e nunca persistem HTML;
- metadados de formato podem alimentar a pesquisa, mas conteúdo bruto, descrições livres e
  identificadores completos permanecem fora do índice.

## Décimo primeiro incremento da v0.2

- central assíncrona de atendimento separada das solicitações operacionais;
- conversa isolada por escritório e cliente, criada somente por contato ativo autenticado;
- estados `WaitingOffice`, `WaitingClient` e `Closed`, com responsável interno reservado;
- histórico acrescentável para abertura, mensagens, encerramento e reabertura;
- referência opcional a uma solicitação e a um documento do mesmo cliente, sem duplicar arquivo;
- páginas `/portal/support` e `/clients/{id}/support` para as duas partes;
- notificação aos responsáveis na abertura e em novas mensagens do cliente, sem copiar texto;
- migração `202610260001_AddSecureSupportInbox` e testes de domínio e integração;
- ADR 0015 posterga SignalR, presença e fila automática até o fluxo assíncrono ser validado.

## Segurança e limitação consciente

`X-Actor-Id` foi removido. O ator vem das claims criadas pelo ASP.NET Core Identity. Membros internos
se vinculam a `TeamMember`; contatos externos se vinculam a um único cliente e exigem MFA. Dados
reais, exposição pública e piloto permanecem proibidos até MFA obrigatório para toda a equipe, HTTPS obrigatório, cofre
de segredos, backup/restauração, observabilidade, análise de ameaças e testes de isolamento de todos
os módulos serem implementados e homologados.

A equipe pode ativar TOTP por conta em `/account/security`, que exige senha atual para
exibir o QR Code e senha mais TOTP para ativar ou regenerar os códigos. O Identity aplica
o desafio no login e aceita códigos de recuperação de uso único. Ativação e regeneração
revogam sessões anteriores e gravam auditoria sem segredos. A entrega usa as tabelas
existentes. Validar manualmente com um administrador e um colaborador fictícios. A
exigência geral e a troca do autenticador da equipe ainda precisam de implementação.

## Planejamento vigente

- roteiro principal: `docs/roadmap-v1.md`;
- decisão de plataforma: `docs/decisions/0002-dotnet-platform.md`;
- primeiro objetivo: equivalência do fluxo vertical na nova plataforma;
- arquitetura inicial: monólito modular com componentes compartilhados apenas quando estáveis.
- Docker é obrigatório em desenvolvimento, testes, homologação e produção;
- toda mudança avalia documentação de usuário, desenvolvedor e IA;
- o software é proprietário e limitado ao uso interno da entidade contábil autorizada;
- `LICENSE` é minuta e exige revisão jurídica antes do piloto;
- a finalidade interna exige repositório privado.

## Compatibilidade dos IDs de migração

A issue #135 corrige a seleção dirigida das migrações históricas. Seus IDs têm 12 dígitos
antes do sublinhado. `CompatibleMigrationsIdGenerator` reconhece esse formato e o padrão
de 14 dígitos, extrai o nome completo e gera novos IDs de 14 dígitos em UTC.

A substituição da interface pública `IMigrationsIdGenerator` é configurada em
`AccountingOfficeDbContext.OnConfiguring`. Os identificadores históricos e os registros
aplicados são preservados. O ensaio de integração reverte e reaplica uma migração por
nome e ID completo, verificando dados do escritório e histórico.

A correção parte diretamente da main e fica em PR própria, independente das entregas
de rotinas, backups e notificações. A PR #134 resolve o nome do alvo pelo gerador do
ambiente e continua compatível com esta implementação.

## Diagnóstico de falhas HTTP

`RequestDiagnosticsMiddleware` adiciona `X-Request-Id` e registra respostas HTTP 4xx
e 5xx com o modelo de rota e a duração. Problem Details reutiliza o identificador.
O console usa JSON com horário UTC. Os eventos HTTP excluem URL concreta, parâmetros
e corpo. O tratador registra o tipo e a pilha para 500, sem copiar a mensagem da exceção.
O procedimento de consulta dos logs está no guia do desenvolvedor.

## Situação do protótipo Django

A matriz `docs/equivalence-v0.1.md` aprovou a substituição funcional. O protótipo foi removido do
projeto ativo em 18 de outubro de 2026, junto com dependências, testes e CI Python. A branch
`archive/django-v0.1-final` preserva o último estado conjunto para consulta e recuperação.

## Histórico de recomendações anteriores

As PRs #138 e #140 foram integradas após a manutenção; a árvore combinada passou com
253 testes .NET, cobertura async de 85,8%, Docker e restauração. CI não substitui o aceite
manual dirigido das novas telas de revisão e evidências.

A issue #151 acrescenta revisões imutáveis ao modelo de títulos do escritório. Alterações
reais de títulos geram número sequencial por escritório, autor e horário. Reenvios iguais
não geram revisão. A tela administrativa mostra até 20 registros no fuso do escritório.
Nas assinaturas anteriores, StartAsync e GenerateAsync usam a mesma criação e copiam o padrão mais recente,
cuja origem fica no ChecklistRevisionId. Rotinas anteriores conservam títulos e origem nula;
não inventar retroativamente uma revisão. WorkflowVersion continua 1, com três etapas.

Mapeamento e proteção ficam em componentes separados. A FK de origem não pode ser trocada
depois da gravação. A migration 20261114000400_AddFiscalChecklistRevisions é aditiva;
a reversão remove o novo histórico e a referência, mas preserva títulos, progresso e ordem
copiados nas competências. A criação da rotina lê os títulos da própria revisão selecionada,
evita misturá-los com uma edição concorrente do modelo e não acrescenta outra ordem de locks.

Evolução posterior: catálogo #189 e seleção explícita/origem #191 implementados. A recorrência
controlada continua na #181, preservando competências já abertas. Novas quantidades ou ordens de
etapas exigem outra definição versionada; não alterar os snapshots da V1.

PRs #81 e #83 integradas; cadastro e ciclo de vida da equipe disponíveis na main.
Vinicius confirmou todos os testes manuais aprovados em 3 de novembro de 2026.
O registro em `docs/validation-v0.2.md` distingue seu aceite da inspeção parcial pelo agente.
Não solicitar repetição integral do roteiro sem nova falha ou alteração que justifique.

Correções pós-homologação: nomes dos responsáveis nas solicitações, fuso do escritório nos painéis,
solicitações e atendimentos, e retorno por tipo de identidade na tela de acesso negado.
PR #84 integrada em 4 de novembro de 2026 (`c9e35a5`). Consolidar encerramento funcional da v0.2.
A PR #90, integrada à main em 5 de novembro de 2026 (`bcfecb5`), implementa a primeira fatia das issues #85–#88:
SignalR por snapshots autorizados, respostas AJAX idempotentes, três toques fornecidos pelo
responsável, PWA sem cache privado e Web Push opcional. Consultar `docs/live-chat-installation.md`
para configuração, limites e testes. A homologação de PWA/Web Push em dispositivos físicos ainda não foi feita;
o transporte push dos testes é simulado. Não apresentar isso como aceite manual do usuário.

Alertas de documentos, presença/digitação, outbox por evento e
validação de carga são evolução posterior. Preservar o objetivo de rotinas por competência da
v0.3. A exigência geral de MFA e os demais portões de produção continuam pendentes; aceite funcional não é
autorização para dados reais.

## Não fazer ainda

- OAuth real do Bling;
- transmissão ao eSocial;
- cálculos de folha ou impostos;
- lançamentos contábeis;
- IA com dados reais;
- armazenamento de certificados ou tokens no banco comum.
- microsserviços antes de necessidade operacional comprovada;
- pacotes compartilhados sem reutilização real em mais de um projeto.
- redistribuir, sublicenciar ou oferecer o software a outra entidade;
- tratar o repositório como projeto de código aberto;
- publicar imagens de contêiner ou artefatos proprietários em registro público.


## Resumo do escritório e futura integração de IA

O assistente local e o Ollama foram retirados. O Resumo do escritório em `/office-summary`
continua disponível para membros com os dados autorizados da própria carteira. A configuração
legada do assistente permanece no esquema existente. O adaptador de texto da OpenAI está
desativado e sem consumidores. [Integração no guia técnico](../developer/README.md#resumo-do-escritório-e-integração-com-a-openai).

## Justificativas de atraso da v0.3

A issue #129 adiciona justificativas em rotinas abertas com prazo interno anterior à data
local do escritório. O motivo tem até 1.000 caracteres e o registro captura autor, horário
e prazo vigente. `FiscalDelayJustification` é imutável no contexto. A auditoria contém
somente a referência e o prazo. A rotina mostra cinco registros recentes e o histórico
autorizado resolve o motivo pelo identificador.

A migração `202611120001_AddFiscalDelayJustifications` é aditiva. O mesmo envio é
idempotente por identificador, autor e motivo normalizado, mesmo após replanejamento.
As travas de operação e rotina preservam essa regra sob concorrência.

A entrega parte da main e é independente das PRs #125, #126 e #128, que aguardam aceite
manual. Alertas e escalonamento da v0.3 seguem como evolução posterior.

## Alertas de prazo fiscal da v0.3

A issue #131 adiciona notificações de vencimento e atraso ao responsável ativo e autorizado
da rotina. O worker é opcional e começa desligado. A seleção usa o dia local do escritório,
clientes ativos ou em onboarding e rotinas abertas. O processamento revalida estado e acesso
sob a trava da competência, com escopo separado para cada rotina.

A migração `202611120002_AddFiscalDeadlineAlerts` preserva competência e prazo na notificação.
O índice parcial único e o `ON CONFLICT DO NOTHING` evitam repetição entre réplicas e após
a leitura. Cada novo prazo ou destinatário elegível pode produzir avisos novos. A emissão
usa o fluxo de notificações já existente e independe de integração de IA.

A entrega parte da main e fica em PR própria, independente das PRs #125, #126, #128 e #130.
O responsável autorizou continuar o desenvolvimento em PRs separadas, com ajustes futuros
por novas alterações. A homologação manual permanece pendente.

A issue #133 acrescenta escalonamento opcional para administradores ativos do próprio
escritório. Rotinas sem responsável, com responsável inativo, perfil de consulta ou sem
acesso de alteração podem ser encaminhadas à administração. O processamento revalida a
atribuição e usa o mesmo índice de deduplicação dos alertas do responsável.

O incremento foi desenvolvido sobre a branch da PR #132 e foi atualizado para a main
após a integração das PRs #125, #126, #128, #130, #132 e #136. A configuração
`FiscalDeadlineAlerts:EscalateUnassigned` começa desligada e exige o worker habilitado
para execução automática. A migração `20261112000300_AddFiscalUnassignedAlerts` registra
os novos tipos e permite remover seus avisos ao reverter a entrega, preservando os
alertas do responsável. O teste integrado exercita a reversão e reaplicação.

A correção da issue #135 foi integrada pela PR #136 e preserva os IDs históricos de
12 dígitos. O teste de reversão obtém o nome do alvo pelo gerador compatível do EF
do ambiente. A nova migração usa o formato padrão de 14 dígitos.

## Agenda de prazos da v0.3

A Carteira fiscal oferece a agenda mensal dos prazos internos já planejados. A mesma
consulta de carteira filtra as datas de vencimento e preserva a competência original em
cada linha. O estado de atraso usa a data local do escritório. A agenda é derivada das
rotinas existentes e não exige migração. Os testes estão em `OfficeTeamFiscalPortfolioTests`.

O filtro de responsável oferece todas as rotinas acessíveis, as atribuídas ao membro da sessão
ou as sem responsável. Funciona por competência e por prazo, preserva a escolha na troca de visão
e delimita os totais. A atribuição vem do planejamento e a carteira continua definindo o acesso.

A visão **Próximos 7 dias** mostra rotinas abertas com prazo de hoje até seis dias
adiante, no fuso do escritório. Usa a consulta existente e mantém o escopo da carteira
e o filtro de responsável. A issue #109 descreve os critérios.

## Correção do envio do chat pelo celular na rede local

Relato do responsável: cliente recebe mensagens, mas não consegue responder no celular por Wi-Fi.
Reproduzida em teste a falha de envio sem `crypto.randomUUID`, indisponível no IP HTTP local.
Adicionado fallback UUID v4 com `crypto.getRandomValues`, sem alterar autorização ou recibos.
Teste cobre envio pelo portal e retry com a mesma chave. Validar a atualização no aparelho;
a reprodução automatizada não é confirmação de homologação física.


## Leitura individual do portal (#91)

A PR #92 integrou à main o contador próprio de mensagens não lidas e confirmação
explícita por contato. A leitura guarda IDs exatos de respostas do escritório, sem alterar histórico
ou pendências. Mensagens novas durante a confirmação ficam não lidas. Ver testes em
`OfficeTeamPortalReadTests.cs` e `tests/frontend/live.test.cjs`. A leitura individual foi validada pelo responsável.
PWA/Web Push em dispositivos físicos e os portões de produção continuam pendentes.

Vinicius confirmou em 5 de novembro que o envio pelo celular passou a funcionar após a correção
LAN HTTP. Esse aceite se limita ao chat bidirecional relatado; não inclui instalação, push real ou
o novo controle de leitura.

## Primeira entrega de rotinas da v0.3 — 6 de novembro de 2026

A issue #93 e a branch `feature/fiscal-routines-by-period` introduzem o checklist fiscal
manual por cliente e competência. A equipe segue três etapas e consulta o progresso pelo
cadastro do cliente. A auditoria registra início e conclusão. A validação cobre acesso por
carteira e perfil, ordem das etapas e concorrência.

A PR #94 inclui documentos fiscais da competência, prazo interno e responsável. Vinicius
confirmou manualmente a lista de documentos e o fluxo de planejamento e checklist. O teste
de instalação pelo Chrome no Android foi adiado para a v1.0. A rotina agora inclui pendências manuais por competência, com registro de resolução e bloqueio
da liberação enquanto houver itens abertos.


O responsável confirmou a validação manual de pendências fiscais e carteira fiscal. A carteira
lista clientes autorizados e suas rotinas por situação, com progresso, prazo e responsável.


O responsável também validou o histórico por competência. A tela reutiliza a auditoria e mostra
início, planejamento, etapas e registros de pendências para membros com acesso ao cliente.


A primeira configuração de modelo fiscal permite ao administrador nomear as três etapas por
escritório. As rotinas guardam uma cópia dos títulos na abertura. As regras e a sequência
continuam ligadas aos identificadores de etapa. A PR #102 foi validada manualmente e integrada.

## Recuperação do ambiente Docker

O comando `scripts/compose-backup.sh` cria uma cópia manual com o web parado e restaura em um
projeto Compose novo. O pacote inclui PostgreSQL, documentos, arquivos fiscais e chaves de
Data Protection, com verificação de integridade. A pesquisa é reconstruível e a caixa de saída
local de recuperação de senha é descartável. O roteiro está no guia do desenvolvedor e
`tests/compose-backup-smoke.sh` exercita a restauração em CI. O portão de produção ainda exige
ativação do agendamento, cópia externa protegida e homologação de recuperação do ambiente.

A issue #124 acrescenta `rotate` para pausa e retomada dos contêineres web, publicação de
cópias verificadas e retenção por quantidade. Backup e restauração usam trava por projeto.
`compose-backup-schedule.sh` mantém um agendamento diário opcional com horário local,
diretório e retenção configuráveis. Há uma tentativa por dia, com marca persistida antes
da execução. O operador usa `rotate` para repetir uma tentativa que falhou. A execução
exige computador e Docker ligados e supervisão do processo no ambiente.

A branch parte da main e é independente da PR #125 de geração de rotinas por competência,
que permanece aguardando aceite manual. Os testes simulados cobrem falhas e retenção e o
CI restaura uma cópia de `rotate` em um projeto Docker isolado. A configuração efetiva
do agendador no computador do operador e a homologação manual seguem pendentes.



### Separação da API e leitura de mensagens

O Program compõe serviços e middleware; os grupos HTTP e a configuração de identidade ficam em Endpoints e Configuration. A API valida o security stamp e traduz a sessão em atores tipados. Os contratos de leitura ficam em Application/Support e as consultas, autorização de carteira e recibos idempotentes em Infrastructure/Support. As implementações revalidam a conta, o escritório e o vínculo ativo; usam IApplicationClock para o horário dos recibos.





A autoria da agenda usa AppointmentActivity, histórico próprio acrescentável, com FKs distintas
para MemberId ou ContactId e exatamente um autor por evento. Não reutiliza audit_events para
atores do portal: essa tabela histórica é vinculada a team_members. Cada pedido tem no máximo
um evento de solicitação, confirmação e cancelamento, protegido contra edição e exclusão.





