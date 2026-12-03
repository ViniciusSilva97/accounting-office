# Estado operacional e sequência até a v1.0

A v0.3 foi aceita para o ambiente interno em 03/12/2026. No commit `a4e0cee90ed8a0c81cbea3bf2df8819407ae2de1`, a imagem compilou e subiu em Docker Desktop no Windows. O responsável confirmou o cenário dirigido da Carteira Fiscal e deu aceite geral à recorrência. O teste isolado de backup e restauração passou. Consulte o [registro de homologação](validation-v0.3.md), a [issue #181](https://github.com/ViniciusSilva97/accounting-office/issues/181) e as evidências de [recorrência #195](https://github.com/ViniciusSilva97/accounting-office/issues/195) e [SLA #204](https://github.com/ViniciusSilva97/accounting-office/issues/204).

Na revisão fiscal anterior, a regressão integrada da #212 registrou 574 testes aprovados, cobertura de 88,4%, build Release e verificação de instrumentação assíncrona.

Os registros de cada incremento abaixo descrevem sua situação na época da entrega.

## Resumo de SLA na carteira (#210)

Implementada consulta agregada de compromissos por competência: situações exclusivas, resultado
registrado e taxa com denominador explícito. Mesma carteira autorizada, SQL e paginação, sem
escrita/migration ou mudança de Docker/armazenamento. [Guia](fiscal-metrics.md)/ADR0034.
Validação e integração registradas na PR da #210. O responsável pretende testar no fim de semana;
nenhum aceite manual é presumido. #204 operacional/#195 e fechamento #181 continuam pendentes.


## SLA e evidência funcional de recuperação (#204/PR #205)

A PR de SLA incorpora a main com indicadores e acrescenta recuperação dirigida dos compromissos
em acompanhamento/cumpridos/descumpridos/cancelados e auditoria. PostgreSQL/arquivos reais e
publicação Release são validados localmente, sem consumir GitHub Actions. A imagem Docker não
foi construída neste executor; containers/implantação continuam com aceite próprio na #204.
[Recuperação nativa](native-recovery-validation.md), [homologação v0.3](validation-v0.3.md).
A PR registra os resultados da suíte combinada e o estado da integração. #181/#195 e produção
não são declaradas concluídas por essa evidência automatizada.


## Incremento de SLA fiscal (#204)

Implementado compromisso explícito de data/hora para liberação, acompanhamento, resultado atômico,
justificativas/versões, cancelamento/reativação e histórico. Reutiliza trava fiscal e preserva metas
antigas; nenhum resultado é presumido para rotinas sem SLA. Guia [SLA](fiscal-routine-sla.md)/ADR0033.
Validação/integração na PR vinculada à #204. Docker mantém os comandos. Indicadores, homologação
manual das fatias, #195 e fechamento v0.3 continuam pendentes; aceites físicos de vídeo/gravações separados.


## Consulta de indicadores fiscais (#208)

Implementada primeira leitura agregada por competência e carteira autorizada, com situação atual,
prazo aberto e distribuição por responsável. Consulta sem gravação, migration, pacote ou alteração
de Docker/armazenamento. [Guia](fiscal-metrics.md)/ADR0034; validação/integração na PR da #208.
Imagem não construída neste executor; recuperação de mídia não alterada. SLA #204/PR #205 mantém
sua pendência Docker/recuperação. Homologação manual e fechamento da v0.3 permanecem separados.


## Política de validação: local por padrão (#206)

Pedido do responsável: CI no GitHub somente manual, evitando disparos push/PR e consumo
involuntário da franquia. Jobs/testes preservados; evidência local mantém build, cobertura >=85%,
guard async e Docker/recuperação pertinentes. [Procedimento](local-validation.md). Execução remota
manual ainda depende do orçamento. A PR #205 integrou o SLA e validou a recuperação nativa. A #204 acompanha imagem e execução em Docker; a #195 acompanha a homologação da recorrência. Os aceites funcionais e a homologação continuam abertos.


## Incremento de dependências fiscais (#202)

Implementada primeira fatia: pré-requisito explícito de liberação entre competências anteriores
do mesmo cliente, com motivo, cancelamento e histórico. Gate final no backend sob FiscalRoutineLock,
sem mudar três etapas, snapshots, prazos ou calendário. Migração aditiva e comandos Docker iguais.
Guia [dependências](fiscal-routine-dependencies.md)/ADR0032. Validação automatizada e integração
são registradas na PR vinculada à #202. Homologação manual ainda não relatada; SLA/indicadores e
fechamento da v0.3 continuam pendentes, assim como #195 e aceites físicos de vídeo/gravações.


Atualização: 18/11/2026 (America/Sao_Paulo). Produto: Empreende Conecta / Accounting Office.
Plano mestre executável: [#179](https://github.com/ViniciusSilva97/accounting-office/issues/179).

Este documento consolida o acompanhamento. O [roteiro](roadmap-v1.md) define escopo e
critérios por versão; o [contexto técnico](ai-context/current-state.md) conserva decisões
de implementação. Registros antigos de PRs e percentuais são históricos, não prioridades atuais.

## Incremento atual — calendário informado pelo escritório

A #200 acrescenta calendário por cliente/competência com vencimento, responsável, referência, conclusão,
cancelamento/reabertura e histórico de versões. Carteira/Consulta e filtros SQL com paginação. Datas são
informadas e conferidas pela equipe; não há agenda oficial importada ou regras legais inferidas.
Rotinas e automação permanecem independentes nesta fatia. Próximos incrementos da #181: dependências/SLA,
indicadores e homologação dirigida. [Guia](fiscal-obligation-calendar.md), ADR0031. Docker sem alterações.

## Incremento atual — processador mensal opt-in

A #198 implementa autorização operacional e execução mensal da #195: calendário/fuso/limites,
claim/lease duráveis, três tentativas, bloqueios para revisão, pausa/reautorização e recibos de
sistema. FISCAL_AUTOMATION_ENABLED=false por padrão, inclusive LAN. Preparação anterior não é
executável; competências/recibos assistidos preservados. Falta homologação manual no ambiente do
responsável para fechar a #195; depois calendário/dependências/SLA e indicadores da #181.
[Guia](fiscal-monthly-automation.md), ADR0030. Sem novo serviço; comandos Docker iguais com opt-in.

## Incremento atual — preparação da autorização automática

A #196 acrescenta revisão administrativa explícita à #195: prévia, aprovação preparada,
revogação e histórico com motivo/autoria, sem alterar competências ou recibos assistidos.
A preparação não habilita execução por si só. A operação foi implementada na #198, com
autorização específica e gate global false; homologação permanece na #195. Homologação manual continua pendente.
[Guia](fiscal-automation-approval.md), ADR 0029. Sem novos serviços ou comandos Docker.

## Como interpretar os estados

| Estado | Evidência necessária |
| --- | --- |
| Planejado | escopo e critério de aceite definidos; não declara código entregue |
| Implementado em PR | código e testes na branch; não está necessariamente na main |
| Integrado | commit mesclado na main e verificações aplicáveis aprovadas |
| Homologado | demonstração dirigida/aceite registrado, com seus limites |
| Pronto para produção | portões de segurança/operação comprovados e liberação explícita |

Uma issue aberta pode representar homologação ou conciliação de evidências de código já integrado.
O número da versão do binário não comprova conclusão funcional de todos os marcos.
Não calcular percentual da v1.0 pela quantidade de versões, telas ou PRs.

## Situação dos marcos

| Marco | Situação consolidada | Restante / condição de conclusão | Rastreamento |
| --- | --- | --- | --- |
| v0.1 — Fundação .NET | concluída; equivalência do protótipo registrada | preservar base, arquitetura, auditoria e testes | [equivalência](equivalence-v0.1.md) |
| v0.2 — Portal/documentos/solicitações | aceite funcional registrado e revisão técnica da matriz concluída | manter as regressões de acesso ao evoluir os módulos | [#5](https://github.com/ViniciusSilva97/accounting-office/issues/5), [aceite](validation-v0.2.md) |
| v0.3 — Rotinas/calendário/SLA | concluída para uso interno em 03/12/2026 | manter as regressões fiscais | [#181](https://github.com/ViniciusSilva97/accounting-office/issues/181), [aceite](validation-v0.3.md) |
| v0.4 — DP operacional | entrada de admissão pelo portal (#217), com solicitação Payroll e histórico | checklist do evento, vínculo, envio/retorno externo e entrega; competência da folha | #179 e seção v0.4 do roteiro |
| v0.5 — Fiscal operacional | planejada como fluxo completo; reaproveita arquivos e rotina fiscal | coleta, divergências, apuração externa acompanhada e entrega de guias | #179 e seção v0.5 |
| v0.6 — Contábil operacional | planejada | movimento, conciliação acompanhada, fechamento externo, revisão e entrega | #179 e seção v0.6 |
| v0.7 — Integrações | planejada para conector real; infraestrutura interna já possui componentes | Bling priorizado, segredos protegidos, retomada/idempotência, reconciliação e falhas | #179 e seção v0.7 |
| v0.8 — Contratação/honorários | escopo detalhado, implementação pendente | catálogo/preços versionados, planos/adicionais, pedido guiado, conversão e cobrança | [#30](https://github.com/ViniciusSilva97/accounting-office/issues/30) |
| v0.9 — Prontidão e piloto | planejada como comprovação do conjunto; há componentes prévios | segurança, operação, navegação/mobile, carga, recuperação e piloto aprovado | #179, [#180](https://github.com/ViniciusSilva97/accounting-office/issues/180), [segurança](security.md) |
| v1.0 — Operação básica completa | objetivo, não release declarada | competência completa de ponta a ponta, achados do piloto corrigidos e nenhum risco crítico aberto | critérios 6 e 7 do roteiro, #179 |

Marcos futuros serão decompostos em issues de implementação ao iniciar cada etapa.
Não duplicar épicos existentes nem criar tarefas regulatórias sem fonte/vigência.

## Ordem do trabalho imediato

1. PRs #178 e #182 integradas. A primeira prepara a concatenação verificada;
   a segunda concilia o planejamento e as evidências do projeto.
2. [#172](https://github.com/ViniciusSilva97/accounting-office/issues/172): finalização
   persistente implementada nesta entrega de homologação, com quota de tentativas,
   retomada, inspeção/decodificação e promoção privada. O resultado interno é separado
   do recibo; validar reuniões longas e o ambiente real.
3. [#173](https://github.com/ViniciusSilva97/accounting-office/issues/173): histórico,
   reprodução/download e concessões/revogação por contato implementados nesta fatia,
   com autorização após o fim da sala. A fatia atual acrescenta remoção confirmada pelo
   administrador, expiração opt-in e quota liberada após limpeza. Restauração dirigida de metadados reais/mídia passa a ser obrigatória no CI.
   Próximo aceite: homologação do operador no ambiente real, sem bloquear a retomada da #181.
4. Concluir homologação física/capacidade do grupo na
   [#171](https://github.com/ViniciusSilva97/accounting-office/issues/171), com aparelhos,
   redes e métricas. Preparar os cenários ao longo de #172/#173; esta é uma dependência
   de homologação, não razão para suspender a implementação.
5. Catálogo #189 e seleção/origem por competência #191 implementados: prévia, confirmação
   com revisão fixada e snapshots preservados. Recorrência assistida #193 entregue, com confirmação
   mensal. Automação com autorização própria implementada na #198, ainda para homologação manual;
   depois calendário/dependências, indicadores e validação dirigida.
6. Prosseguir v0.4 → v0.5 → v0.6 → v0.7 → v0.8; consolidar navegação e piloto na v0.9;
   concluir os critérios da v1.0.

Esta ordem organiza o desenvolvimento atual. Segurança, compatibilidade e testes são
aplicados em todas as entregas; não ficam adiados para a v0.9.

## Frentes transversais

| Frente | Já disponível / evidência | Pendência |
| --- | --- | --- |
| Escritório virtual — #153 | agenda, recepção, sala, participantes e vídeo em grupo integrados; captura/upload na PR #177 | #172/#173 e homologação #171; vídeo/gravação públicos permanecem desligados |
| Arquivos — #19 | fundação e múltiplos adaptadores com entregas registradas nos guias | conciliar aceite e priorizar novos formatos pelo uso; não presumir suporte a todo leiaute |
| Tempo real — #85/#86 | implementação inicial na PR #90; chat bidirecional relatado; leitura individual na PR #92 | conciliar critérios e definir futuras regras de presença/fila/transferência |
| PWA/push — #87/#88 | implementação inicial opcional na PR #90 | aparelhos físicos, atualização, sessão/logout, consentimento e entrega real; Android adiado até a v1.0 |
| Assistente interno | ajuda e consultas operacionais autorizadas sob demanda | análise de documentos/autonomia em escopo e PRs próprios; não declarar autonomia completa entregue |

Guias de arquivos: [desenvolvedor](developer/business-files.md),
[contexto técnico](ai-context/business-files.md). Comunicação: [plano](realtime-pwa-plan.md).

## Aceites e melhoria adiada

O aceite da v0.2 em [validation-v0.2.md](validation-v0.2.md) é relato do responsável;
não exigir repetição integral sem nova falha ou alteração que a justifique.

Vinicius relatou execução da versão e realização de gravação após os aceites. Teve
dificuldade com a aba anterior e entrou pela aba atualizada. Não foi diagnosticada a causa;
não tratar o fechamento de aba como requisito técnico definitivo. A revisão geral dos
caminhos e da continuidade fica na #180, adiada por decisão explícita do responsável até
completar as funcionalidades. Problemas de segurança/integridade continuam prioritários.

Vinicius informou o resultado de uma gravação específica: recibo AwaitingValidation,
job Ready, uma tentativa e Failure=None. Isso confirma a finalização relatada, sem
reescrever o recibo. A fatia atual da #173 oferece histórico/player/download autorizado;
Vinicius aprovou a entrega de histórico/player em relato geral. Não foi fornecido roteiro
detalhado de áudio, aparelhos ou desempenho; isso não equivale à homologação de capacidade.
Guias: [histórico](recording-history.md) e [retenção](recording-retention.md). A remoção/limpeza
é implementada com exclusão automática false; restauração dirigida tem harness automatizado; operação no ambiente real segue pendente.

## Definição de pronto e limites

- issue com critério de aceite; PR pequena e revisável;
- autorização vigente, isolamento, autoria e histórico preservados;
- testes adequados, CI, mínimo de 85% e guard async; Docker/migrations avaliados;
- documentação de usuário/desenvolvedor/IA atualizada ou impacto justificado;
- código integrado não substitui homologação nem libera dados reais;
- antes de produção: MFA obrigatório da equipe (ativação opcional já existe), segredos,
  HTTPS, retenção/LGPD, recuperação, observabilidade, contratos e piloto comprovados;
- motores próprios de folha/apuração/escrituração não integram a primeira v1.0;
- automação oficial de WhatsApp e gateway automático de pagamento ficam para evolução;
- autonomia completa do assistente não foi aprovada como condição de bloqueio da v1.0;
- licença interna e restrições de distribuição permanecem vigentes.

## Manutenção do acompanhamento

Ao integrar ou homologar uma fatia, atualizar a issue correspondente, este estado, o
roteiro quando seu escopo mudar e o contexto de IA. Registrar evidência e limite de aceite.
Não fechar o plano mestre antes de todos os fluxos e portões obrigatórios serem comprovados.

## Conhecimento regulatório — evolução planejada

A [#187](https://github.com/ViniciusSilva97/accounting-office/issues/187) e o
[ADR 0025](decisions/0025-regulatory-knowledge.md) organizam fontes e regras revisadas no
GitHub, publicação versionada, importação no PostgreSQL e avaliações explicáveis por empresa.
Direção arquitetural aceita; sem implementação ou sincronização ativa. Começar por uma
orientação interna delimitada, com revisão e testes, ao reavaliar a etapa fiscal/v0.5;
a integração da calculadora RTC será estudada em fatia própria, também na v0.7.
Preservam-se a prioridade da #181, os critérios atuais da v1.0 e a estratégia integration-first.

## Catálogo e seleção fiscal da v0.3

A [#189](https://github.com/ViniciusSilva97/accounting-office/issues/189) entrega publicação
versionada; a [#191](https://github.com/ViniciusSilva97/accounting-office/issues/191) permite
selecionar revisão por competência na abertura/lote, com prévia, isolamento e origem preservada.
[Catálogo](fiscal-template-catalog.md), [seleção](fiscal-model-selection.md), ADRs 0026/0027.
Recorrência assistida #193 está disponível. Automação, calendário, dependências e indicadores já estão integrados. Resta conciliar a homologação dirigida com os critérios da #181. Não representa fechamento da v0.3.


## Recorrência assistida da v0.3

A [#193](https://github.com/ViniciusSilva97/accounting-office/issues/193) acrescenta configuração
mensal, prévia/confirmação administrativa, responsável, pausa/retomada, cursor e recibos.
Não há worker ou geração automática nesta entrega. Modo Assisted não autoriza background.
[Guia](fiscal-recurrence.md), ADR 0028. Automação e homologação permanecem na #181.
