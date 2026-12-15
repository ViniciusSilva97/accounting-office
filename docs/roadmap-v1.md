# Roteiro técnico e funcional até a v1.0

A #212 exercita o fechamento fiscal de ponta a ponta. O aceite dirigido usa o [roteiro da v0.3](validation-v0.3.md).

Os registros de cada incremento abaixo descrevem sua situação na época da entrega.

## SLA agregado da v0.3 (#210)

Primeiro resumo de cumprimento no painel usa somente resultados explícitos do SLA integrado.
Ausentes/pendentes/cancelados não entram na taxa. [Guia](fiscal-metrics.md)/ADR0034,
[homologação](validation-v0.3.md). Sem métricas presumidas de horas/capacidade nem mudanças de
Docker/armazenamento. Validação/integração na PR da #210; teste do operador previsto para o fim
de semana e ainda não relatado. #204 operacional, #195 e critérios restantes da #181 seguem abertos.


## Próximo aceite da v0.3 após o SLA (#204/PR #205)

SLA e indicadores coexistem na revisão de integração. Recuperação dirigida preserva dados,
histórico e retomada em PostgreSQL/arquivos reais; ver [procedimento nativo](native-recovery-validation.md).
[Homologação v0.3](validation-v0.3.md) reúne os cenários do operador, com evidências ainda pendentes.
Construção da imagem e operação em containers não foram verificadas neste executor e continuam
separadas da validação funcional local. #195, critérios restantes da #181 e métricas adicionais
precisam de aceite/escopo; não declarar versão ou produção concluídas por inferência.


## Avanço de SLA da v0.3 (#204)

Primeira fatia implementada: compromisso opcional de liberação por competência, data/hora explícita,
justificativa, cancelamento/reativação e histórico por versão. Liberação captura resultado atomicamente
sob trava fiscal comum; limite inclusivo e fuso preservado. Sem inferir metas ou horários históricos,
sem mudar planejamento diário, V1, calendário ou recorrência. [Guia](fiscal-routine-sla.md)/ADR0033.
Validação/integração na PR da #204; indicadores e homologação manual seguem na #181. Não concluir
v0.3/produção nem revisar navegação #180 por inferência.


## Avanço dos indicadores da v0.3 (#208)

Primeira consulta de situação por competência: carteira atual, contagens de rotinas e distribuição
por responsável. SQL agrega após autorização; sem gravar estados ou estimar horas/capacidade.
[Guia](fiscal-metrics.md)/ADR0034. Validação local e integração na PR da #208. Independente do
SLA #204/PR #205, integrado com recuperação nativa validada e aceite Docker pendente. Homologação e demais aceites da #181/v0.3
continuam abertos; esta fatia não declara a versão ou produção concluídas.


## Avanço de dependências da v0.3 (#202)

Primeira fatia implementada: competências anteriores do mesmo cliente podem ser vinculadas
manualmente como pré-requisitos da liberação final, com motivo/histórico e cancelamento sem delete.
A ordem de competências evita ciclos e a liberação terminal preserva o resultado. Rotinas antigas,
três etapas e calendário independentes. [Guia](fiscal-routine-dependencies.md)/ADR0032.
Integração/validação na PR da #202; homologação manual, SLA e indicadores seguem na #181.
Não concluir v0.3/produção ou revisitar navegação #180 por inferência.


**Produto:** Accounting Office — Central do Escritório Contábil  
**Data da decisão:** 14 de outubro de 2026  
**Status:** documento principal de planejamento  
**Stack-alvo:** .NET 10 LTS, ASP.NET Core, Entity Framework Core e PostgreSQL

## Incremento de calendário da v0.3

A #200 entrega a primeira agenda configurável de obrigações informadas pelo escritório, com cadastro
por cliente/competência, vencimento e histórico de planejamento/situação. Não substitui a agenda de
prazos internos da rotina nem importa legislação. Dependências, SLA e indicadores continuam em PRs
próprias da #181, junto à homologação das novas fatias. [Guia](fiscal-obligation-calendar.md),
[ADR0031](decisions/0031-manual-fiscal-obligation-calendar.md).

## Incremento operacional da v0.3 — geração mensal

A #198 implementa a operação da #195 com autorização específica de calendário/limites, identidade
de sistema, tentativas/recuperação e supervisão. Preparação #196 e Assisted não ativam execução.
Processador global desligado por padrão, com opt-in explícito e autorização por cliente. Código
entregue não equivale à homologação manual ou ao fechamento da #195/v0.3. Próximos módulos:
calendário/dependências/SLA, indicadores e validação dirigida. [Guia](fiscal-monthly-automation.md),
[ADR0030](decisions/0030-fiscal-monthly-automation.md).

## Incremento da v0.3 — preparação antes da automação

A #196 entrega prévia, decisão administrativa explícita e revogação da preparação para a #195.
Na fatia #196 não havia processador. A #198 acrescentou operação e autorização próprias
de calendário, limites e identidade de sistema, com gate global false; nenhuma preparação
atual poderá habilitar background silenciosamente. Recorrência assistida permanece disponível.
Depois da automação: calendário/dependências/SLA, indicadores e homologação da #181.
[Guia](fiscal-automation-approval.md), [ADR 0029](decisions/0029-fiscal-automation-approval-preparation.md).

## Acompanhamento consolidado

A situação atual e a ordem das próximas entregas estão em [project-status.md](project-status.md)
e no [plano mestre #179](https://github.com/ViniciusSilva97/accounting-office/issues/179).
Este roteiro conserva os escopos e os critérios de aceite de cada marco. Checklists e
percentuais datados abaixo são evidências históricas; não substituem o estado consolidado.
Implementação, integração, homologação e liberação para produção são estados diferentes.

## 1. Objetivo da v1.0

A v1.0 deverá permitir que um escritório contábil pequeno opere o atendimento básico de seus
clientes em um único ambiente, com segurança, rastreabilidade e integração com sistemas
especializados.

O produto será o centro operacional do escritório. Ele organizará clientes, equipe, documentos,
solicitações, prazos, aprovações, comunicação, honorários, indicadores e integrações. Nesta etapa,
ele não substituirá os motores oficiais de contabilidade, folha, fiscal ou transmissão de
obrigações.

### Definição de sucesso

A v1.0 estará pronta quando o escritório conseguir:

1. cadastrar e implantar um cliente;
2. controlar responsáveis, contratos, serviços e competências;
3. receber documentos e solicitações pelo portal;
4. acompanhar rotinas contábeis, fiscais e trabalhistas;
5. registrar prazos, pendências, aprovações e entregas;
6. enviar dados e receber resultados de sistemas especializados por conectores;
7. entregar guias, relatórios e documentos ao cliente;
8. controlar honorários e situação de cobrança;
9. consultar indicadores operacionais;
10. comprovar quem realizou cada ação relevante.

## 2. Princípios do produto

### 2.1 Integration-first

- Bling e outros ERPs poderão fornecer dados operacionais.
- Sistemas contábeis especializados continuarão responsáveis por cálculo e processamento oficial.
- Conectores serão implementados por contratos versionados e adaptadores substituíveis.
- Falha em fornecedor externo não poderá corromper o estado interno.
- Toda sincronização terá idempotência, rastreabilidade e possibilidade de reprocessamento.

### 2.2 Segurança e privacidade desde a fundação

- isolamento de dados por escritório e cliente;
- menor privilégio e autorização por política;
- MFA antes do uso com dados reais;
- segredos fora do banco de aplicação;
- trilha de auditoria acrescentável;
- criptografia em trânsito e em repouso;
- política de retenção, exportação e descarte;
- backup e restauração testados;
- dados pessoais limitados ao necessário para a finalidade do processo.

### 2.3 Modularidade antes de distribuição

Começaremos como monólito modular. Cada módulo possuirá fronteiras explícitas e poderá evoluir
independentemente, mas não criaremos microsserviços antes de existir necessidade operacional
demonstrada.

### 2.4 Reutilização com responsabilidade

Componentes técnicos estáveis poderão ser compartilhados entre sistemas. Regras específicas do
escritório contábil permanecerão neste produto.

**Pode ser compartilhado:** autenticação, auditoria, resultados, paginação, observabilidade,
mensageria, Outbox, armazenamento, notificações e contratos técnicos.

**Não deve ser compartilhado automaticamente:** regras fiscais, trabalhistas, contábeis,
precificação, fluxo de atendimento ou estados próprios de cada domínio.

## 3. Arquitetura-alvo

### 3.1 Tecnologias

| Camada | Escolha inicial |
| --- | --- |
| Plataforma | .NET 10 LTS |
| Backend | ASP.NET Core Web API |
| Persistência | Entity Framework Core |
| Banco transacional | PostgreSQL |
| Pesquisa operacional | Meilisearch como índice secundário reconstruível |
| Interface web | ASP.NET Core Razor Pages na v0.1; reavaliar separação somente com necessidade comprovada |
| Tarefas assíncronas | Background services com fila durável quando necessária |
| Contêineres | Docker e Compose em desenvolvimento, testes, homologação e produção |
| Observabilidade | logs estruturados, métricas, traces e health checks |
| Testes | unidade, integração, contrato, arquitetura e ponta a ponta |
| Entrega | GitHub Actions, migrações controladas e imagens versionadas |

A versão LTS será usada para reduzir atualizações disruptivas. A política oficial informa suporte
do .NET 10 até novembro de 2028. Antes de cada release de produção, o ciclo de suporte deverá ser
revalidado.

### 3.2 Estrutura da solução

A árvore abaixo é uma proposta de arquitetura-alvo do planejamento inicial, não a árvore
implementada. A solução atual usa Domain, Application, Infrastructure e Api, conforme o
[guia do desenvolvedor](developer/README.md#estrutura-implementada). Não reorganizar diretórios
ou criar BuildingBlocks/módulos sem necessidade demonstrada e decisão própria.

```text
src/
├── AccountingOffice.Api/
├── AccountingOffice.Web/
├── BuildingBlocks/
│   ├── Domain/
│   ├── Application/
│   ├── Infrastructure/
│   └── Web/
└── Modules/
    ├── Identity/
    ├── Offices/
    ├── Clients/
    ├── Onboarding/
    ├── ServiceDesk/
    ├── Documents/
    ├── WorkManagement/
    ├── PayrollDesk/
    ├── FiscalDesk/
    ├── AccountingDesk/
    ├── Billing/
    ├── Integrations/
    ├── Notifications/
    ├── Reporting/
    └── Audit/

tests/
├── UnitTests/
├── IntegrationTests/
├── ArchitectureTests/
└── EndToEndTests/
```

### 3.3 Padrões autorizados

Os padrões serão usados quando resolverem um problema concreto:

- **Strategy:** regras variáveis, políticas de prazo e seleção de integração;
- **Factory:** criação de agregados com invariantes;
- **Adapter:** APIs de ERP, folha, contabilidade, armazenamento e notificações;
- **Decorator:** autorização, auditoria, cache e telemetria;
- **Domain Events:** efeitos internos após mudanças confirmadas;
- **Outbox:** publicação confiável de eventos após a transação;
- **Result:** erros de negócio previsíveis sem exceções como fluxo normal;
- **Specification:** consultas reutilizáveis quando a complexidade justificar;
- **State:** fluxos com transições relevantes e auditáveis.

Não será criado um repositório genérico apenas para ocultar o Entity Framework Core. Abstrações
devem proteger uma fronteira real, não aumentar cerimônia.

### 3.4 Regras de dependência

- domínio não depende de banco, interface web ou fornecedor externo;
- módulos não acessam tabelas internas de outros módulos diretamente;
- integrações entram por portas definidas pela aplicação;
- alterações de estado relevantes produzem auditoria;
- ações assíncronas devem ser idempotentes;
- horário será armazenado em UTC e apresentado no fuso do escritório;
- dinheiro usará tipo decimal e moeda explícita;
- CPF, CNPJ, competência e identificadores externos serão objetos de valor validados.

## 4. Módulos necessários para o básico do escritório

| Módulo | Responsabilidade na v1.0 |
| --- | --- |
| Identidade e acesso | equipe, clientes, papéis, políticas, sessões e MFA |
| Escritórios | dados do escritório, unidades, configurações e marca |
| Clientes | PF/PJ, estabelecimentos, contatos, regimes informativos e responsáveis |
| Contratos e serviços | serviços contratados, vigência, escopo, honorários e reajustes |
| Onboarding | coleta inicial, checklist, responsáveis, aceite e ativação |
| Atendimento | solicitações, conversas, anexos, prioridade, SLA e aprovação |
| Documentos | recebimento, classificação, competência, versão e entrega |
| Rotinas e prazos | tarefas recorrentes, calendário, dependências e evidências |
| Departamento pessoal | admissões, férias, afastamentos, alterações, desligamentos e folha |
| Fiscal | documentos fiscais, apuração externa, pendências, guias e obrigações |
| Contábil | movimento, conciliação acompanhada, fechamento, demonstrações e livros |
| Financeiro do escritório | honorários, cobranças, recebimentos e inadimplência |
| Integrações | conectores, sincronizações, webhooks, reconciliação e falhas |
| Notificações | comunicação interna, portal e canais externos permitidos |
| Indicadores | produtividade, atrasos, documentos faltantes, SLA e integrações |
| Auditoria | autoria, data, motivo, estado anterior e novo estado quando aplicável |

### 4.1 Limite regulatório da v1.0

Os módulos de departamento pessoal, fiscal e contábil controlarão a operação e a troca de dados,
mas não implementarão inicialmente motores próprios para:

- cálculo oficial de folha, encargos ou rescisões;
- cálculo e apuração definitiva de tributos;
- assinatura e transmissão direta ao eSocial, SPED, EFD-Reinf ou DCTFWeb;
- escrituração oficial completa de livros contábeis;
- armazenamento comum de certificados digitais e tokens permanentes.

Essa fronteira reduz risco e preserva a possibilidade de integração com fornecedores diferentes.

## 5. Roadmap executável

Cada versão deverá terminar com uma demonstração funcional, testes automatizados e documentação
atualizada. Uma versão não será encerrada apenas porque as telas existem.

### v0.1 — Fundação .NET e primeiro fluxo vertical

**Objetivo:** substituir a fundação Django por uma base .NET sustentável.

- criar solução e monólito modular;
- configurar PostgreSQL, EF Core, migrações e Docker;
- implementar identidade da equipe e autorização por escritório;
- portar escritório, cliente, atribuição, onboarding e auditoria;
- criar API e interface mínima do fluxo;
- configurar logs, health checks e CI;
- portar os testes de comportamento existentes;
- registrar decisões arquiteturais em ADRs.

**Aceite:** um administrador cria o escritório, cadastra um cliente, atribui responsável, conclui o
onboarding e consulta a auditoria; tudo é coberto por testes de integração.

**Progresso em 15 de outubro de 2026:**

- [x] solução modular, domínio e casos de uso em .NET 10;
- [x] PostgreSQL, EF Core e migração inicial;
- [x] Dockerfile, Compose e health checks;
- [x] escritório, equipe, cliente, atribuição, onboarding e auditoria portados;
- [x] API mínima e testes de domínio/integração;
- [x] CI compila, testa e constrói a imagem;
- [x] autenticação real com ASP.NET Core Identity e políticas;
- [x] interface web mínima do fluxo;
- [x] testes de arquitetura, cobertura e demonstração de equivalência;
- [x] substituição formal da referência Django.

### v0.2 — Portal, documentos e solicitações

**Objetivo:** abrir um canal seguro entre cliente e equipe.

- usuário externo vinculado a empresas autorizadas;
- solicitações com tipo, estado, prazo, responsável e prioridade;
- comentários, menções, anexos e histórico;
- recebimento e classificação de documentos;
- notificações internas;
- painel de pendências da equipe e do cliente;
- políticas de acesso testadas por cenário;
- pesquisa global de clientes, solicitações, documentos e arquivos, com filtros de autorização.

**Aceite:** cliente envia um documento ou solicitação, acompanha o andamento e recebe a entrega
sem visualizar dados de outra empresa.

**Progresso em 31 de outubro de 2026:**

- [x] contatos internos por cliente, com papel, unicidade de e-mail e auditoria;
- [x] identidade externa vinculada aos contatos, convite de uso único e MFA;
- [x] portal básico com vínculo por claims e teste negativo de acesso às rotas internas;
- [x] QR Code local, login por recuperação e troca protegida do autenticador;
- [x] validação manual do fluxo inicial de convite, senha, autenticador e portal no Docker;
- [x] abertura, listagem e triagem de solicitações com histórico e isolamento por cliente;
- [x] comentários e aprovações nas solicitações;
- [x] menção estruturada e notificação direcionada entre membros autorizados do escritório;
- [x] anexos por vínculo rastreável com o módulo de documentos;
- [x] recuperação de senha temporária, não enumerável, auditada e com revogação de sessões;
- [x] documentos, versões, classificação e entrega;
- [x] notificações internas e painel de pendências da equipe;
- [x] painel de pendências do cliente;
- [x] repetir testes de isolamento para solicitações, documentos e anexos.
- [x] central assíncrona de atendimento com histórico e vínculos opcionais;
- [x] validar o fluxo de atendimento manualmente nos dois portais (aceite do responsável registrado em `validation-v0.2.md`);
- [ ] adicionar presença, capacidade e fila ao vivo somente após validar a necessidade operacional.

### v0.3 — Rotinas, calendário e SLA

**Objetivo:** controlar o trabalho recorrente do escritório.

- modelos de tarefas por serviço e perfil de cliente;
- geração por competência;
- dependências, responsáveis, revisores e evidências;
- calendário de obrigações configurável;
- alertas, escalonamento e justificativa de atraso;
- visão diária, semanal e mensal;
- indicadores de prazo e capacidade.

**Aceite:** o fechamento de uma competência gera o conjunto esperado de tarefas, bloqueia
conclusões inválidas e evidencia atrasos e responsáveis.

**Primeira entrega (#93):** checklist manual de pré-fechamento fiscal, com início por
cliente e competência, três etapas sequenciais, autoria registrada, documentos fiscais do
mês e planejamento com prazo e responsável. A rotina também permite registrar e resolver pendências antes da liberação. A configuração inicial do modelo permite ajustar os nomes das três etapas por escritório.

**Agenda de prazos internos:** a carteira fiscal reúne, por mês de vencimento, os prazos
planejados das competências acessíveis, com filtro por situação e link para cada rotina.
A visão **Próximos 7 dias** reúne os prazos das rotinas abertas mesmo na virada do mês.

**Justificativas de atraso (#129):** registro do motivo em rotinas abertas com prazo
vencido na data local do escritório. Preserva autor, horário e prazo do momento, com
consulta na rotina e no histórico da competência.

**Alertas fiscais (#131):** notificações opcionais de vencimento e atraso para o responsável
ativo e autorizado, com competência, prazo e deduplicação por destinatário e situação.

**Escalonamento administrativo (#133):** avisos opcionais para os administradores ativos
quando a rotina vence hoje ou está em atraso e está sem responsável habilitado.

**Evidências por competência (#139):** vínculo opcional a uma versão específica do documento
fiscal, com autoria, retirada lógica e histórico. Novas versões não substituem a evidência.

**Revisor da liberação (#137):** designação opcional, diferente do responsável, com
liberação final pelo revisor autorizado e histórico de substituição e remoção.

**Assistente interno experimental:** ajuda sobre o uso do sistema e atalho autorizado
para os próximos prazos. Ativação por escritório e avaliação com dados fictícios (#111).

### Escritório virtual — agenda, sala e gravações

A frente #153 já possui agenda, recepção, sala integrada com chat/documentos, convites e
vídeo em grupo. Captura e upload privados foram integrados na PR #177. A PR #178 foi integrada com a concatenação verificada; a entrega atual acrescenta
finalização persistente/decodificação em homologação local na PR #183. A fatia atual da #173
acrescenta histórico, reprodução/download e concessões/revogação por contato.

A fatia atual da #173 acrescenta remoção confirmada, retenção opt-in e quota após limpeza.
Restauração dirigida da #173 agora é obrigatória no CI. Próxima sequência: homologação operacional; homologação
física/capacidade do grupo na #171.
A participação em vídeo não amplia acesso ao acervo. Grupo/gravação permanecem desligados
no perfil público. Estado completo e limites: [project-status.md](project-status.md).

Por decisão do responsável, a revisão de abas/caminhos e facilidade de acesso fica na #180,
após completar as funcionalidades, junto à revisão de experiência da v0.9.
Catálogo de modelos/recorrência fiscal continua na #181 como frente da v0.3.

### Evolução transversal — tempo real, instalação e notificações

**Atualização de 5 de novembro de 2026:** a PR #90 entregou a implementação inicial de SignalR,
chat, sons, PWA e Web Push opcional. Chat bidirecional confirmado pelo responsável no celular;
instalação e push em dispositivos físicos ainda não homologados. A #91 acrescentou leitura
individual no portal, validada e integrada na PR #92. Mantém o objetivo de rotinas por competência da v0.3.

| Ordem | Entrega | Rastreamento | Critério principal |
| --- | --- | --- | --- |
| 1 | Notificações em tempo real, começando pela equipe | [#85](https://github.com/ViniciusSilva97/accounting-office/issues/85) | sessões atualizam contadores, recuperam estado após reconexão e respeitam revogação |
| 2 | Chat ao vivo sobre o histórico existente | [#86](https://github.com/ViniciusSilva97/accounting-office/issues/86) | troca bidirecional persistida, sem duplicação em retentativas ou acesso cruzado |
| 3 | PWA instalável no desktop e celular | [#87](https://github.com/ViniciusSilva97/accounting-office/issues/87) | instalação/atualização por plataforma, sessão válida e nenhum conteúdo privado em cache offline |
| 4 | Web Push por usuário e dispositivo | [#88](https://github.com/ViniciusSilva97/accounting-office/issues/88) | opt-in, preferências, logout/revogação e recuperação de assinaturas expiradas |

As implementações iniciais das quatro frentes foram integradas pela PR #90; #85/#86
acompanham consolidação e critérios remanescentes, #87/#88 acompanham homologação física
e lacunas de implementação identificadas. A disponibilidade do cliente e do colaborador será tratada separadamente.
Presença, fila, capacidade e transferência precisam de regras operacionais antes da implementação.

SignalR transporta avisos de alterações confirmadas; o banco e os handlers autorizados continuam
sendo a fonte de verdade. O portal precisa de notificações persistentes próprias antes de receber
os mesmos canais. Autorização de conexão não substitui revalidação de acesso durante a sessão.

Instalação usa o mesmo produto web, sem lojas ou app nativo. Web Push exige consentimento,
HTTPS no ambiente publicado e suporte do dispositivo; pode funcionar sem janela aberta, mas
não garante entrega nem leitura. Sair/trocar de conta remove a associação de push anterior.
Avisos não contêm mensagens ou dados fiscais. Conteúdo privado não será disponibilizado offline.

A configuração e o teste de instalação pelo Chrome no Android ficam para a v1.0.

Detalhamento: [plano de comunicação e PWA](realtime-pwa-plan.md).

**Catálogo e seleção (#189/#191):** modelos por serviço/perfil internos, prévia/publicação
e escolha da revisão vigente para a competência na abertura individual/em lote. Padrão ainda
disponível; novas rotinas preservam origem/títulos e competências existentes não são alteradas.
[Catálogo](fiscal-template-catalog.md), [seleção](fiscal-model-selection.md). Próxima fatia da #181:
automação da recorrência; a base assistida #193 já tem configuração mensal, confirmação,
pausa/retomada e recibos ([guia](fiscal-recurrence.md)). Calendário/dependências, indicadores e
homologação continuam pendentes.

### v0.4 — Departamento pessoal operacional

**Objetivo:** controlar solicitações e entregas trabalhistas sem criar um motor de folha.

- trabalhadores e vínculos mínimos para operação;
- admissão, férias, afastamento, alteração e desligamento;
- validações documentais e checklist por evento;
- controle mensal da folha processada externamente;
- importação ou registro de recibos e guias;
- aprovação do cliente quando aplicável;
- adaptador preparado para o sistema de folha escolhido.

**Aceite:** uma admissão percorre solicitação, conferência, envio externo, retorno, entrega e
auditoria; a competência da folha mostra pendências e situação final.

O desligamento operacional registra o último dia e a referência da folha, com autoria e
preservação da admissão. O fluxo acumulado de DP segue para homologação no Docker com PostgreSQL.

### v0.5 — Fiscal operacional

**Objetivo:** controlar entrada de documentos, processamento e entrega fiscal.

- atendimento pelo escritório, da coleta à entrega, para clientes que preferem telefone, atendimento presencial ou mensagem;
- colaboradores operam os clientes da carteira atribuída e administradores podem assumir atendimentos do escritório. O histórico registra o autor e o canal de cada abertura assistida;
- primeira entrega de atendimento assistido na admissão, com reaproveitamento da abertura, da coleta e da entrega nos fluxos fiscais;
- quando a etapa exigir confirmação do cliente fora do portal, registrar quem confirmou, quando, o canal e o comprovante disponível;
- importação e classificação de documentos fiscais disponíveis;
- competências, estabelecimentos e situação do processamento;
- pendências e divergências;
- controle de apuração realizada no motor externo;
- guias, relatórios e comprovantes;
- acompanhamento de obrigações conforme perfil do cliente;
- reconciliação de dados do ERP com o retorno contábil.

**Aceite:** a equipe identifica documentos faltantes, acompanha a apuração externa e entrega as
guias com rastreabilidade de origem e aprovação. Uma empresa atendida pelo escritório percorre
o fluxo com autoria dos colaboradores registrada e sem precisar de conta no portal.

A abertura assistida registra a origem da solicitação fiscal e permite guardar a decisão
recebida fora do portal. Os documentos podem ser vinculados ao cartão. A rotina registra a
apuração após a liberação, com autoria e referência, e a entrega fiscal assistida guarda a
versão exata do documento. A reconciliação por arquivos compara chaves e totais em CSVs
normalizados e permite homologar o fluxo com exemplos fictícios. O fechamento da versão
ainda depende da homologação completa.

### v0.6 — Contábil operacional

**Objetivo:** organizar o fechamento contábil e a entrega de relatórios.

- recebimento do movimento financeiro e documentos de suporte;
- checklist de conciliação e pendências;
- situação do fechamento por competência;
- integração com o sistema contábil escolhido;
- entrega de balancete, balanço, DRE e livros quando aplicáveis;
- aceite, comentários e histórico do cliente;
- trilha entre documento de origem e entrega.

**Aceite:** a competência contábil percorre coleta, conferência, processamento externo, revisão e
entrega com evidências completas.

### v0.7 — Integrações e automação confiável

**Objetivo:** reduzir digitação e dar visibilidade às falhas.

- cofre de segredos e rotação;
- OAuth quando suportado;
- primeiro conector real, priorizando o Bling;
- sincronização incremental e webhooks idempotentes;
- Outbox, retentativas com limite e fila de falhas;
- reconciliação e reprocessamento supervisionado;
- contratos de integração e testes em sandbox;
- painel de saúde dos conectores.

**Aceite:** uma sincronização interrompida pode ser retomada sem duplicar dados, e toda falha
relevante aparece para um responsável.

### v0.8 — Contratos, honorários e gestão do escritório

**Objetivo:** controlar a relação comercial básica com o cliente.

- planos e serviços contratados;
- vigência, reajuste e serviços adicionais;
- honorários recorrentes e avulsos;
- cobranças, recebimentos e inadimplência;
- integração futura com provedor de pagamento;
- indicadores de carteira, receita e capacidade;
- exportações administrativas.

**Aceite:** o escritório identifica o que cada cliente contratou, o que deve cobrar e quais valores
estão pendentes, sem executar contabilidade financeira completa dentro do produto.

### Evolução transversal — ativação de módulos por escritório

A administração poderá configurar a disponibilidade de sala de reuniões, chat e solicitações de serviços por escritório. Cada módulo poderá ficar desativado, disponível à equipe ou disponível à equipe e aos clientes autorizados. A publicação de documentos no portal terá um controle próprio. A equipe continuará operando os documentos internos e os fluxos de departamento pessoal conforme as permissões existentes.

| Perfil de uso | Sala, chat e solicitações | Documentos no portal |
| --- | --- | --- |
| Atendimento online | Módulos escolhidos disponíveis à equipe e aos clientes autorizados | Disponíveis se o escritório habilitar a publicação |
| Operação interna com portal de documentos | Módulos escolhidos disponíveis à equipe | Disponíveis aos contatos autorizados de cada cliente |
| Operação interna | Módulos escolhidos disponíveis à equipe | Desativados |

- O escritório pode combinar as opções. O perfil do usuário, a atribuição à carteira e os vínculos de cada contato continuam determinando o acesso aos dados. Cada contato vê apenas os documentos de seu cliente liberados para ele.
- As opções por escritório complementam as configurações do ambiente. Um recurso indisponível no ambiente permanece indisponível na administração. O painel deve indicar dependências que impeçam a ativação.
- Quando um módulo estiver desativado para um público, a interface remove seus atalhos e o servidor bloqueia o uso por links diretos, API e conexões em tempo real. A desativação preserva os dados e o histórico e registra quem alterou a configuração e quando.
- A abertura de solicitações pelo portal e a operação pelo escritório têm controles distintos. Ao restringir a abertura pelo portal, a equipe pode continuar a operação interna com a própria autoria.

**Sequência proposta:** na v0.8, começar pelos controles administrativos de disponibilidade e pela aplicação a documentos, solicitações, sala e chat em entregas separadas. Na v0.9, validar no piloto os três perfis, incluindo mudança de configuração com sessões abertas, isolamento entre escritórios e clientes, e reativação com o histórico preservado.

### v0.9 — Segurança, piloto e prontidão operacional

**Objetivo:** provar a operação com clientes-piloto e eliminar riscos críticos.

- MFA, gestão de sessões e revisão de privilégios;
- política de retenção e atendimento aos direitos do titular;
- criptografia, gestão de segredos e rotação;
- backup e restauração testados;
- observabilidade, alertas e runbooks;
- testes de carga dos fluxos principais;
- revisão de acessibilidade e experiência móvel;
- importação inicial e plano de reversão;
- piloto com dados controlados e aceite formal.

**Aceite:** os portões de produção da seção 7 são comprovados por evidências, não apenas marcados
como concluídos.

### v1.0 — Operação básica completa

**Objetivo:** liberar o sistema como central operacional principal do escritório.

- correção dos achados do piloto;
- documentação de operação e suporte;
- treinamento da equipe;
- termos, política de privacidade e contratos revisados;
- plano de suporte e resposta a incidentes;
- migração dos primeiros clientes;
- monitoramento de KPIs e revisão pós-lançamento.

**Aceite:** os fluxos críticos da seção 6 funcionam de ponta a ponta, o escritório consegue operar
uma competência completa e não existe risco crítico aberto.

## 6. Fluxos críticos de aceite da v1.0

1. **Novo cliente:** proposta aceita → contrato → cadastro → documentos → responsáveis →
   onboarding → ativação.
2. **Rotina mensal:** competência aberta → tarefas geradas → documentos recebidos → pendências
   tratadas → processamento externo → revisão → entrega → encerramento.
3. **Admissão:** cliente solicita → documentos validados → equipe confere → sistema externo
   processa → retorno registrado → comprovante entregue.
4. **Fiscal:** documentos importados → divergências resolvidas → apuração externa acompanhada →
   guia entregue → ciência registrada.
5. **Contábil:** movimento recebido → conciliação acompanhada → fechamento externo → relatórios
   revisados → entrega registrada.
6. **Cobrança:** serviço contratado → honorário gerado → cobrança registrada → recebimento ou
   inadimplência acompanhada.
7. **Incidente de integração:** falha detectada → retentativa segura → fila de falha → responsável
   notificado → reprocessamento → reconciliação.
8. **Auditoria:** ação sensível pesquisável por usuário, cliente, data, objeto e correlação.

## 7. Portões obrigatórios para produção

Nenhum dado real será inserido antes de todos os itens críticos estarem comprovados.

- [ ] autorização por escritório e cliente testada automaticamente em todos os módulos;
- [ ] MFA obrigatório para equipe e disponível para clientes;
- [ ] segredos armazenados em serviço apropriado;
- [ ] HTTPS, headers de segurança e cookies seguros;
- [ ] logs sem senhas, tokens, documentos ou dados pessoais desnecessários;
- [ ] backup automático e restauração testada;
- [ ] migrações reversíveis ou com plano de correção;
- [ ] monitoramento, alertas e runbooks;
- [ ] política LGPD, retenção, exportação e descarte;
- [ ] contratos de fornecedores e limites das APIs validados;
- [ ] testes em sandbox ou homologação;
- [ ] plano de resposta a incidente;
- [ ] revisão de dependências e vulnerabilidades;
- [ ] aceite do piloto e plano de reversão.

## 8. Qualidade e definição de pronto

Uma história somente estará pronta quando:

- regra e critério de aceite estiverem explícitos;
- autorização tiver sido considerada;
- testes adequados estiverem aprovados;
- falhas esperadas tiverem tratamento;
- logs e auditoria forem suficientes;
- alteração de banco possuir migração;
- documentação de usuário, desenvolvedor e IA estiver atualizada ou marcada como não afetada;
- Docker, Compose, imagens e migrações afetadas tiverem sido validados;
- licenças de novas dependências tiverem sido verificadas;
- CI estiver verde;
- nenhuma credencial ou dado real estiver no repositório;
- demonstração funcional tiver sido realizada.

Metas iniciais:

- cobertura de regras de domínio críticas: 100%;
- cobertura global mínima: 85%;
- zero vulnerabilidade crítica conhecida;
- zero acesso cruzado entre clientes nos testes;
- todas as integrações com contrato e testes de idempotência;
- restauração de backup exercitada antes do piloto.

## 9. Indicadores da operação

- percentual de tarefas concluídas no prazo;
- clientes com documentos pendentes;
- tempo de primeira resposta;
- tempo de ciclo por tipo de solicitação;
- competências fechadas e atrasadas;
- taxa de retrabalho;
- falhas de integração e tempo de recuperação;
- solicitações por responsável;
- honorários emitidos, recebidos e vencidos;
- satisfação do cliente após entregas relevantes.

## 10. Migração do protótipo Django — concluída

1. [x] preservar o código como referência de comportamento durante a migração;
2. [x] registrar a mudança de plataforma em ADR;
3. [x] criar a solução .NET e a arquitetura-base;
4. [x] portar o primeiro fluxo vertical, sem tradução arquivo por arquivo;
5. [x] reescrever os testes como especificações de comportamento;
6. [x] comparar e aprovar os critérios de aceite do fluxo antigo e do novo;
7. [x] tornar .NET a única fonte de verdade;
8. [x] preservar o último estado conjunto em `archive/django-v0.1-final`;
9. [x] remover código, dependências, testes e CI Django da árvore ativa;
10. [x] manter `docs/equivalence-v0.1.md` como evidência histórica.

## 11. Governança do desenvolvimento

- `main` permanece sempre executável;
- cada incremento nasce de issue com critério de aceite;
- mudanças arquiteturais relevantes exigem ADR;
- pull requests pequenos e revisáveis;
- pacotes compartilhados somente após repetição comprovada;
- dependências centralizadas e atualizadas de forma controlada;
- releases versionadas e acompanhadas de changelog;
- regras regulatórias não serão fixadas no código sem vigência, fonte e teste;
- integrações externas serão versionadas e monitoradas.
- Docker será o caminho oficial e reproduzível entre ambientes;
- usuário, desenvolvedor e IA terão documentação própria e continuamente atualizada;
- o produto permanecerá proprietário, sem redistribuição ou sublicenciamento;
- a licença e o contrato da entidade autorizada serão revisados juridicamente antes do piloto.

## 12. Referências oficiais verificadas

- [.NET releases, patches and support](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support)
- [Manual de Orientação do eSocial — versão S-1.3](https://www.gov.br/esocial/pt-br/documentacao-tecnica/manuais/mos-s-1-3-consolidada-ate-a-no-s-1-3-07-2026.pdf)
- [EFD-Reinf — Receita Federal](https://www.gov.br/receitafederal/pt-br/acesso-a-informacao/perguntas-frequentes/sped/efd-reinf/efdr)
- [DCTFWeb — Receita Federal](https://www.gov.br/receitafederal/pt-br/assuntos/orientacao-tributaria/declaracoes-e-demonstrativos/DCTFWeb)
- [Escrituração Contábil Digital — ECD](https://www.gov.br/sped/pt-br/assuntos/escrituracoes-digitais/ecd)
- [Escrituração Contábil Fiscal — ECF](https://www.gov.br/sped/pt-br/assuntos/escrituracoes-digitais/ecf)

As referências regulatórias servem para delimitar processos e integrações. A aplicação não deverá
copiar regras transitórias sem revisão profissional e validação da vigência.

## 13. Próximas ações e critérios de acompanhamento

O [plano mestre #179](https://github.com/ViniciusSilva97/accounting-office/issues/179)
coordena os marcos; [project-status.md](project-status.md) registra a situação consolidada.

1. PRs #178 e #182 integradas, preservando as evidências de código e planejamento.
2. Homologar #172: finalização persistida, quota de tentativas, reinício, validação do WebM e limpeza.
3. Registrar a homologação operacional da #173; o CI já verifica restauração de mídia/concessões/remoção.
4. Homologar grupo/dispositivos/redes/capacidade na #171, preparando os testes ao longo da implementação.
5. Usar a regressão da #212 como referência, registrar a homologação de recorrência (#195) e implantação (#204) e conciliar os critérios da #181.
6. Executar os marcos v0.4 a v0.8 segundo seus critérios; revisar experiência na #180/v0.9,
   comprovar os portões de produção e encerrar o piloto antes da v1.0.

A revisão da matriz de isolamento da #5 está registrada em [segurança](security.md#matriz-de-isolamento-automatizada).
A homologação funcional H01–H16 e E01–E08 já foi relatada e está em
[validation-v0.2.md](validation-v0.2.md); não repetir integralmente sem nova falha/alteração.
MFA opcional da equipe, backup e outras bases já implementadas não equivalem à comprovação
de todos os portões de produção. A v0.9 reúne essas evidências, sem adiar segurança dos incrementos.

A melhoria de abas após os aceites foi explicitamente adiada pelo responsável para a #180.
PWA/push em aparelhos físicos continuam pendentes; instalação Android fica até a v1.0.
Autonomia completa do assistente e formatos futuros de arquivos não são bloqueadores
automáticos da v1.0 sem escopo/critério aprovado. Não publicar datas ou percentuais arbitrários.

## Conhecimento regulatório — evolução planejada

A [#187](https://github.com/ViniciusSilva97/accounting-office/issues/187) e o
[ADR 0025](decisions/0025-regulatory-knowledge.md) organizam fontes e regras revisadas no
GitHub, publicação versionada, importação no PostgreSQL e avaliações explicáveis por empresa.
Direção arquitetural aceita; sem implementação ou sincronização ativa. Começar por uma
orientação interna delimitada, com revisão e testes, ao reavaliar a etapa fiscal/v0.5;
a integração da calculadora RTC será estudada em fatia própria, também na v0.7.
Preservam-se a prioridade da #181, os critérios atuais da v1.0 e a estratégia integration-first.
