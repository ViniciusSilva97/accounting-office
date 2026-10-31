# Central de Arquivos e Validações

A fundação do módulo foi entregue pela PR #22 e a central unificada pela PR #24. A primeira
fatia especializada de NF-e/NFC-e está associada à issue #25.

## Componentes implementados

- `BusinessFile`: original imutável, hash, proprietário e ciclo de processamento.
- `BusinessFileAnalysis`: adaptador, versão, duração e resultado.
- `BusinessFileFinding`: erro, aviso, informação, divergência ou sugestão.
- `BusinessFileArtifact`: relatório ou arquivo derivado separado do original.
- `BusinessFileReference`: referência fiscal acrescentável armazenada somente como SHA-256.
- `IBusinessFileHandler`: contrato versionado por formato.
- `BusinessFileHandlerCatalog`: seleção determinística por prioridade.
- `LocalBusinessFileStorage`: gravação por streaming, limite, SHA-256 e chave aleatória.
- `GenericXmlBusinessFileHandler`: reconhecimento estrutural com DTD e entidades externas proibidos.
- `NFeXmlBusinessFileHandler`: detecção e validação XSD de NF-e/NFC-e 4.00, com metadados operacionais mascarados.
- `BusinessFileXmlSchemaValidator`: validação local reutilizável com pacotes oficiais incorporados
  e resolução restrita.
- `BusinessFileSchemaCatalog`: seleção central do pacote ativo por tipo de documento e leiaute.
- `NFeEventXmlBusinessFileHandler`: detecção de eventos de NF-e, com prioridade sobre o XML genérico.
- `NationalNfseXmlBusinessFileHandler`: detecção da NFS-e nacional 1.00/1.01 e validação XSD 1.01.
- `CTeXmlBusinessFileHandler`: detecção do CT-e modelo 57 e validação XSD geral do leiaute 4.00.
- `MDFeXmlBusinessFileHandler`: detecção do MDF-e modelo 58 e validação XSD geral do leiaute 3.00.
- `Afd004BusinessFileHandler`: leitura fixa, CRC, NSR e trailer do AFD 004.
- `Aej002BusinessFileHandler`: leitura delimitada, referências e trailer do AEJ 002.
- `OfxBusinessFileHandler`: leitura segura de extratos OFX SGML e XML.
- `Cnab240BusinessFileHandler`: leitura estrutural de remessa e retorno FEBRABAN 240.
- `IBusinessFilePreviewBuilder`: contrato independente para projeções de leitura humana.
- `BusinessFilePreviewBuilderCatalog`: seleção determinística do visualizador por prioridade.
- `NFeXmlBusinessFilePreviewBuilder`: projeção segura e efêmera de NF-e/NFC-e.
- `NFeEventXmlBusinessFilePreviewBuilder`: projeção segura de eventos e retornos de NF-e.
- `NationalNfseXmlBusinessFilePreviewBuilder`: projeção segura da NFS-e nacional.
- `CTeXmlBusinessFilePreviewBuilder`: projeção segura de CT-e, carga e prestação de transporte.
- `MDFeXmlBusinessFilePreviewBuilder`: projeção segura de manifesto, percurso, veículo e vínculos.
- `Afd004BusinessFilePreviewBuilder`: projeção mascarada de marcações e eventos de ponto.
- `Aej002BusinessFilePreviewBuilder`: projeção mascarada de jornada pós-processada.
- `OfxBusinessFilePreviewBuilder`: projeção mascarada de conta, saldos e lançamentos.
- `Cnab240BusinessFilePreviewBuilder`: projeção mascarada dos campos comuns, lotes e detalhes.

## Entrada unificada

`UnifiedFileIntakeHandler` classifica somente extensões explicitamente aceitas e delega para o
caso de uso existente:

- PDF/PNG/JPEG → `ClientDocument`;
- XML/TXT/CSV/OFX/AFD/AEJ/REM/RET → `BusinessFile`.

A fachada não mistura os agregados nem duplica suas regras. O portal deriva ClientId e ContactId
das claims; o escritório recebe o ClientId da rota e valida o membro. O título de documentos é
opcional na entrada e usa o nome seguro do arquivo como alternativa.

## Fluxo operacional do motor

`upload → SHA-256 → idempotência → persistência → fila → seleção do adaptador → análise → achados`

O upload individual é processado no mesmo caso de uso para permitir o teste vertical. O
`UploadBusinessFileHandler` possui entradas separadas para escritório e portal, mas compartilha
a mesma rotina de armazenamento, idempotência e análise. As variantes `HandleWithResultAsync` e
`HandlePortalWithResultAsync` retornam `WasDuplicate`, permitindo que a interface confirme a
idempotência sem apresentar o envio como um novo arquivo. Listagem e download possuem autorização
específica para membro do escritório ou contato ativo do cliente.

## Lote e fila durável

A issue #68 adiciona `QueueBusinessFileBatchHandler` sem modificar o contrato do envio individual.
O lote aceita de 1 a 20 arquivos analisáveis, limita cada item a 10 MB e a soma declarada a 50 MB.
Cada item chama a mesma autorização, gravação por streaming, SHA-256 e idempotência do
`UploadBusinessFileHandler`, mas usa as variantes `QueueWithResultAsync` ou
`QueuePortalWithResultAsync`. Cada arquivo é confirmado em sua própria unidade de trabalho; uma
duplicidade ou rejeição não desfaz os demais.

`BusinessFileProcessingWorker` consulta IDs no estado `Queued`, em ordem de criação, e abre um
escopo de dependências separado para cada processamento. O PostgreSQL é a fila durável: a aplicação
não depende de memória ou de um broker para retomar itens depois de um reinício. Falhas antes da
transição terminal deixam o item enfileirado para nova tentativa; falhas controladas pelo adaptador
resultam em `Failed`. `BusinessFileProcessing` configura habilitação, intervalo de consulta e
tamanho do ciclo. `BusinessFileProcessingCoordinator` serializa as análises dentro da instância e
impede que o worker dispute um item com o envio individual ou com a reanálise síncrona.

A issue #72 adiciona `IBusinessFileProcessingLeaseProvider` ao caminho comum do processador. A
implementação PostgreSQL mantém uma conexão dedicada e tenta obter
`pg_try_advisory_lock` com uma chave de 64 bits derivada de SHA-256 do identificador do arquivo e
de um namespace fixo. Worker, envio individual e reanálise passam pela mesma trava; somente quem a
obtém inicia uma análise. A liberação ocorre em `DisposeAsync`, e o encerramento da conexão também
elimina a trava caso a instância seja interrompida. Arquivos diferentes usam chaves independentes.

Esse claim permite múltiplas réplicas sem tabela ou migration. O estado `Queued` continua sendo a
fila durável, o coordenador local continua reduzindo disputa dentro da instância e o envio
individual permanece síncrono para preservar o fluxo vertical já validado. Uma réplica que não
obtém a trava apenas devolve o snapshot atual e não cria análise concorrente.

## Observabilidade e retomada

A issue #70 reutiliza `BusinessFileAnalysis` como trilha de execução. Se a abertura, leitura da
sonda ou seleção do adaptador falhar antes de uma análise existir, `ProcessBusinessFileHandler`
cria uma execução `BusinessFileSafeReadHandler`, grava somente o resumo sanitizado e termina o
arquivo em `Failed`. Exceções brutas, `StorageKey` e conteúdo não saem da camada de aplicação.

`GetOperationsDashboardHandler` consulta `BusinessFile` somente para os `ClientId` já autorizados e
projeta estados `Queued`, `Processing` e `Failed`. O painel mostra contadores separados e até dez
itens operacionais. A retomada permanece no `ReanalyzeBusinessFileHandler`: ele revalida membro,
escritório, atribuição e propriedade, volta o agregado para a fila e acrescenta outra análise. Não
há tabela, migration ou mecanismo de retry paralelo nesta fatia.

A issue #76 classifica como antigo um item `Queued` há mais de 10 minutos ou `Processing` há mais de
30 minutos. Itens antigos produzem `Stalled`; na ausência deles, falhas produzem `Attention`, e o
restante resulta em `Normal`. A avaliação é calculada por usuário sobre clientes acessíveis, não
persiste estado, não reprocessa automaticamente e não participa de `/health/ready`.

## Adaptador NF-e/NFC-e

O adaptador possui prioridade 100 e antecede o XML genérico, que permanece como fallback com
prioridade 10. A seleção exige o namespace `http://www.portalfiscal.inf.br/nfe` e raiz `NFe` ou
`nfeProc`; extensão e MIME não bastam. O modelo 55 resulta em `NF-e` e o modelo 65 em `NFC-e`.

A versão 1.3.0 do adaptador aceita o leiaute 4.00, seleciona o pacote pelo catálogo, valida a
estrutura XSD e extrai número, série,
data de emissão, chave mascarada, participantes mascarados, totais e protocolo. Versão não
suportada e modelo desconhecido viram achados estruturados. Regras fiscais, validação
criptográfica da assinatura e consulta à SEFAZ permanecem explicitamente fora desta fatia.

O validador usa o pacote oficial `PL_010f_v1.04`, publicado no Portal Nacional da NF-e em
31/08/2026 para NF-e/NFC-e 4.00. Os cinco XSDs necessários ficam versionados em
`BusinessFiles/Schemas/NFe/PL_010f_v1.04` e incorporados no assembly. O resolvedor aceita somente
os nomes presentes nesse pacote, bloqueia DTD e não acessa arquivos externos nem rede. A origem e
os hashes SHA-256 são registrados no `README.md` da pasta.

`BusinessFileSchemaCatalog` mantém pacotes ativos e legados lado a lado. A chave de seleção é
tipo de documento + leiaute; somente um pacote pode estar ativo para cada chave. O handler não
conhece mais o nome do pacote nem a lista de arquivos. Para atualizar um schema governamental:

1. preservar a pasta e a definição anteriores como legadas;
2. adicionar a nova pasta imutável, seus hashes e recursos incorporados;
3. registrar a nova definição e marcar somente ela como ativa para o leiaute;
4. ampliar as amostras e executar todo o CI antes da publicação.

O catálogo não baixa atualizações e não aceita upload de schema pela interface. Mudanças continuam
passando por revisão de código, testes e implantação, evitando substituição silenciosa em produção.

O pacote possui elemento global `NFe`, mas não um schema para a raiz processada `nfeProc`.
Consequentemente, quando o arquivo possui `nfeProc`, a validação é aplicada ao elemento filho
`NFe`; o protocolo continua sujeito às inspeções estruturais existentes. Erros persistem apenas
contagem e primeira linha/posição, nunca a mensagem bruta do schema nem trechos do XML. Os códigos
estáveis são `NFE_XSD_VALID`, `NFE_XSD_INVALID` e `NFE_XSD_WARNING`.

### Eventos de NF-e

O adaptador de eventos possui prioridade 110, reconhece as raízes `evento` e
`procEventoNFe` no namespace oficial e diferencia o cancelamento pelo código `110111`.
A versão 1.1.0 aceita o leiaute 1.00 e extrai tipo, sequência, data, chave relacionada, autor,
justificativa presente e retorno informado. Chave, CNPJ/CPF e protocolos são mascarados.

O formato detectado, como **Evento de cancelamento NF-e**, pode participar da projeção existente
da pesquisa global. Justificativa, conteúdo bruto, chaves completas e protocolos não devem ser
indexados. O PostgreSQL continua sendo a fonte oficial e o índice secundário permanece
reconstruível.

### Relações fiscais normalizadas

A issue #48 adiciona referências fiscais acrescentáveis com `Scheme`, `ValueHash` e `Role`. O
adaptador NF-e/NFC-e 1.3.0 registra a chave como `PrimaryDocument`; o adaptador de eventos 1.1.0
registra a mesma chave como `RelatedDocument`. O valor completo existe apenas em memória durante a
análise e é convertido imediatamente em SHA-256 normalizado. Snapshot, interface e Meilisearch não
recebem a chave nem o hash.

`BusinessFileSnapshotFactory.CreateForClient` cruza as referências somente quando escritório,
cliente, esquema e hash coincidem. A projeção é bidirecional e independente da ordem de envio, mas
não cria uma afirmação fiscal: relacionar dois XMLs não valida assinatura, autorização ou situação
na SEFAZ. Reanálises são idempotentes e não duplicam referências. Novos tipos documentais devem
declarar um esquema estável, como `CTE_ACCESS_KEY`, sem criar colunas específicas no agregado.

### NFS-e de padrão nacional

O adaptador possui prioridade 105 e reconhece somente a raiz `NFSe` no namespace
`http://www.sped.fazenda.gov.br/nfse`. Ele suporta leitura dos leiautes 1.00 e 1.01; outros
leiautes recebem achado estruturado e permanecem preservados. O formato detectado é
**NFS-e nacional**, distinto dos diversos XML municipais que continuam no adaptador genérico.

A versão 1.1.0 segue a documentação de produção do Sistema Nacional NFS-e consultada em
25/10/2026 e valida o leiaute 1.01 com o pacote
`NFSe-ESQUEMAS_XSD-v1.01-20260209`. Os quatro XSDs necessários ficam incorporados no assembly e
usam o mesmo resolvedor local restrito da NF-e. O leiaute 1.00 continua reconhecido para leitura,
mas recebe `NFSE_LAYOUT_UNSUPPORTED` enquanto não houver pacote ativo próprio. Os resultados
estáveis são `NFSE_XSD_VALID`, `NFSE_XSD_INVALID` e `NFSE_XSD_WARNING`; falhas persistem somente
contagem e primeira posição. A análise também extrai número, competência, processamento,
identificador mascarado, prestador, tomador, serviço, ISSQN e totais declarados.

O formato e o leiaute podem integrar a pesquisa global. Descrição do serviço, XML bruto, chave
completa, CNPJ/CPF/NIF e inscrições não devem ser indexados.

### CT-e modelo 57

O adaptador possui prioridade 104, reconhece as raízes `CTe` e `cteProc` somente no namespace
`http://www.portalfiscal.inf.br/cte` e aceita o modelo 57. CT-e OS modelo 67, eventos e MDF-e
permanecem fora desta fatia. A versão 1.1.0 extrai identificação, participantes, percurso, carga,
valores da prestação, protocolo e chave mascarada; a chave é persistida somente como SHA-256 no
esquema `CTE_ACCESS_KEY`.

O leiaute 4.00 usa o pacote oficial local `PL_CTe_400_NT2026.004_RTC_1.00`, republicado em
16/10/2026. Cinco XSDs versionados validam a estrutura geral do elemento `CTe`. O elemento filho é
validado quando o original possui raiz `cteProc`; protocolo e modal específico continuam sujeitos
às inspeções do adaptador. A validação XSD geral não substitui a segunda etapa de validação
específica do modal descrita pelo projeto CT-e.

Os resultados estáveis são `CTE_XSD_VALID`, `CTE_XSD_INVALID` e `CTE_XSD_WARNING`. Erros guardam
somente contagem e primeira linha/posição. O resolvedor aceita exclusivamente os recursos
incorporados e não acessa rede nem sistema de arquivos.

### MDF-e modelo 58

O adaptador possui prioridade 103, reconhece as raízes `MDFe` e `mdfeProc` somente no namespace
`http://www.portalfiscal.inf.br/mdfe` e aceita o modelo 58. A versão 1.1.0 extrai identificação,
percurso, emitente, veículo, condutores, totais, protocolo e chaves relacionadas mascaradas; a
chave primária é persistida somente como SHA-256 no esquema `MDFE_ACCESS_KEY`.

O leiaute 3.00 usa o pacote oficial local `PL_MDFe_300b_NT012025_1.03`, publicado em 10/10/2025.
Quatro XSDs versionados validam a estrutura geral do elemento `MDFe`. O elemento filho é validado
quando o original possui raiz `mdfeProc`; protocolo e modal específico continuam sujeitos às
inspeções do adaptador. Os resultados estáveis são `MDFE_XSD_VALID`, `MDFE_XSD_INVALID` e
`MDFE_XSD_WARNING`, sempre sem persistir mensagens brutas do schema ou conteúdo do XML.

### AFD de controle de ponto

O adaptador possui prioridade 90 e reconhece o cabeçalho fixo do Arquivo Fonte de Dados sem
depender da extensão. A primeira versão interpreta somente o leiaute **004**, publicado pelo MTE
em 31/07/2026. Leiautes anteriores recebem o formato `AFD (leiaute não suportado)` e permanecem
armazenados sem serem tratados como falha genérica.

`Afd004Reader` lê no máximo 5 MB e 200 mil linhas em ISO-8859-1, rejeita bytes nulos e linhas acima
de 4.096 caracteres. O parser não persiste a linha bruta: produz somente cabeçalho, registros
normalizados, trailer e indicadores técnicos. Ele confere:

- tamanho fixo dos registros 1 a 9;
- versão 004 no cabeçalho;
- ordem estritamente crescente do NSR;
- CRC-16/KERMIT dos tipos 1 a 5;
- presença e formato hexadecimal do hash SHA-256 declarado no tipo 7;
- quantidades dos tipos 2 a 7 contra o trailer;
- terminação CRLF e registro de assinatura após o trailer.

A conferência do hash tipo 7 nesta fatia valida somente seu formato. A assinatura CAdES/P7S não é
verificada criptograficamente; o marcador destacado é apenas reconhecido e a limitação aparece
nos achados e na visualização. O adaptador não gera AEJ, não apura horas e nunca altera o AFD.

Fonte controlada: [Portal REP do MTE](https://www.gov.br/trabalho-e-emprego/pt-br/assuntos/inspecao-do-trabalho/fiscalizacao-do-trabalho/rep)
e [leiaute oficial do AFD](https://www.gov.br/trabalho-e-emprego/pt-br/assuntos/inspecao-do-trabalho/fiscalizacao-do-trabalho/leiaute-do-arquivo-fonte-de-dados-afd.pdf),
consultados em 28/10/2026.

### Extratos OFX

O adaptador possui prioridade 80 e reconhece `OFXHEADER` e o corpo `<OFX>` pelo conteúdo. Ele
aceita OFX 1.x em SGML e OFX 2.x em XML, sem depender de extensão ou MIME. A primeira versão
interpreta extratos bancários `STMTRS` e de cartão `CCSTMTRS`; outros conjuntos de mensagens não
são tratados como extrato suportado.

`OfxReader` lê no máximo 10 MB e 100 mil transações. DTD e entidades são proibidos antes do parse;
o dialeto XML também passa por `XmlReader` com resolução externa desabilitada e limite de
caracteres. O parser extrai somente campos conhecidos e confere:

- versão e sintaxe declaradas;
- moeda, período, conta e tipo de extrato;
- data, valor e FITID de cada `STMTTRN`;
- repetição de FITID dentro do extrato;
- saldo contábil e saldo disponível declarados;
- estrutura mínima e presença dos blocos suportados.

Conta, banco, agência, FITID e número de documento aparecem mascarados. Nome e histórico de
lançamentos são projetados apenas depois da autorização de download já existente e não entram na
pesquisa. Cada tabela visual fica limitada a 200 linhas. O adaptador não concilia, não classifica,
não corrige o arquivo e não confirma dados junto à instituição financeira.

Fonte controlada: [OFX Work Group — Financial Data Exchange](https://financialdataexchange.org/about-fdx/ofx-work-group/)
e [OFX Banking 2.3](https://financialdataexchange.org/common/Uploaded%20files/OFX%20files/OFX%20Banking%20Specification%20v2.3.pdf),
consultados em 28/10/2026.

### Remessa e retorno CNAB 240

O adaptador possui prioridade 75 e reconhece o arquivo por um cabeçalho de 240 posições com banco,
lote `0000` e tipo de registro `0`; extensão e MIME não são suficientes. A versão inicial lê os
campos comuns do Padrão FEBRABAN 240, inclusive código de remessa/retorno, versão do leiaute,
geração, lotes, detalhes e trailers.

`Cnab240Reader` limita o original a 10 MB e 250 mil registros, rejeita bytes nulos, tabulações e
qualquer linha diferente de 240 posições. A inspeção confere:

- cabeçalho e trailer de arquivo, códigos de banco e contagens declaradas;
- cabeçalho e trailer de cada lote e sua quantidade de registros;
- ordem e vínculo dos registros com o lote aberto;
- sequência dos detalhes tipo 3;
- terminação CRLF, emitindo aviso quando estiver ausente.

CNPJ/CPF, convênio, agência, conta, banco e sequência aparecem mascarados nos achados e na
visualização. O adaptador não transmite o arquivo, não confirma aceite ou liquidação e não
implementa variações contratuais de bancos. Novas versões e produtos devem evoluir em
tabelas/versionadores próprios, sem espalhar posições fixas pelas Razor Pages.

A versão 1.1.0 interpreta somente o par padrão `T/U` de retorno de títulos em cobrança. O segmento
T fornece identificação do título, vencimento, valor nominal, pagador e motivo; o U fornece
acréscimos, descontos, valor pago, valor líquido e datas declaradas. O parser exige a ordem T → U,
confere o mesmo movimento nos dois registros e trata todos os valores como inteiros com duas casas
decimais implícitas. T sem U, U sem T e valor não numérico integram os problemas estruturais.

Os achados persistidos armazenam somente quantidades e totais; documento, nosso número, inscrição
e conteúdo livre não são persistidos neles nem enviados ao índice de pesquisa. A projeção efêmera
autorizada limita a tabela a 200 títulos e mascara identificadores. A tradução de C044 mantém uma
lista central; código desconhecido continua visível como código, sem interpretação inventada.

A versão 1.2.0 acrescenta os segmentos `P/Q` da remessa de títulos em cobrança. O P fornece
movimento, agência/conta do beneficiário, nosso número, carteira, documento, vencimento, valor
nominal, referência da empresa e moeda. O Q fornece inscrição, nome e localização do pagador. O
parser exige P antes de Q, confere lote e movimento e considera Q obrigatório somente para entrada
de títulos (`01`), conforme o leiaute; nas instruções e alterações, sua ausência não invalida o
arquivo. Datas e valores usam as posições fixas oficiais e duas casas decimais implícitas.

Os achados da remessa persistem apenas quantidades, completude e valor nominal agregado. Dados do
pagador e identificadores do título existem somente na projeção efêmera autorizada, limitada a 200
linhas e com máscara. A versão não gera, corrige nem transmite CNAB.

Fonte controlada: [FEBRABAN — Layouts](https://portal.febraban.org.br/pagina/3425/33/pt-br/layout-febraban)
e **Layout Padrão FEBRABAN 240 posições V10.9**, segmentos P/Q, T/U e descrições C004/C044,
consultados em 30/10/2026.

### AEJ de jornada

O adaptador possui prioridade 95 e reconhece o cabeçalho delimitado do Arquivo Eletrônico de
Jornada sem depender da extensão. A primeira versão interpreta somente o leiaute **002**,
publicado pelo MTE em 31/07/2026. Outras versões recebem o formato
`AEJ (leiaute não suportado)` e permanecem armazenadas sem interpretação indevida.

`Aej002Reader` lê no máximo 10 MB e 250 mil linhas em ISO-8859-1, rejeita bytes nulos e linhas
acima de 4.096 caracteres. O parser não persiste a linha bruta e confere:

- cabeçalho 01, registros 02 a 08, trailer 99 e marcador de assinatura;
- tipos, quantidades, comprimentos e formatos de datas, horas e campos numéricos;
- contagens dos registros 01 a 08 contra o trailer;
- unicidade e referências entre REPs, vínculos, horários, marcações, matrículas e ausências;
- obrigatoriedade de REP para marcação original e de horário na primeira entrada;
- presença de motivo para inclusão manual ou desconsideração;
- matrícula eSocial quando o mesmo CPF possui múltiplos vínculos;
- terminação CRLF prevista no leiaute.

A projeção limita cada tabela a 200 linhas e mascara CPF/CNPJ, identificador de REP e matrícula.
Marcações incluídas, desconsideradas, pré-assinaladas e por exceção são destacadas para revisão,
sem presumir irregularidade. O adaptador não valida criptograficamente o P7S, não gera ou altera
AEJ, não calcula jornada ou folha e não conclui conformidade trabalhista.

Fonte controlada: [Portal REP do MTE](https://www.gov.br/trabalho-e-emprego/pt-br/assuntos/inspecao-do-trabalho/fiscalizacao-do-trabalho/rep)
e [leiaute oficial do AEJ](https://www.gov.br/trabalho-e-emprego/pt-br/assuntos/inspecao-do-trabalho/fiscalizacao-do-trabalho/leiaute-do-arquivo-eletronico-de-jornada-aej.pdf),
consultados em 28/10/2026.

## Apresentação e horário

Os códigos dos achados permanecem estáveis na persistência e nas APIs, mas a interface usa
`BusinessFilePresentation` para exibir rótulos em português. Datas da linha do tempo são
convertidas por `OfficeTimeZoneResolver` a partir do fuso IANA salvo em `Office.Timezone`; a UI
não usa `DateTimeOffset.ToLocalTime()`, pois o contêiner Docker opera em UTC. A emissão da NF-e é
formatada pelo adaptador preservando a data e hora declaradas no XML.

### Visualização semântica

Análise e visualização possuem contratos separados. `IBusinessFileHandler` produz achados
persistidos e auditáveis; `IBusinessFilePreviewBuilder` produz uma projeção efêmera, somente após
`DownloadBusinessFileHandler` autorizar o acesso ao original. Dessa forma, o visualizador não
contorna isolamento, não persiste HTML e não altera o agregado.

`BuildBusinessFilePreviewHandler` limita a sonda a 128 KiB, escolhe o construtor pelo catálogo e
entrega seções, campos e tabelas neutras à Razor Page. A interface faz a codificação HTML; nenhum
fragmento executável do arquivo é renderizado. O XML continua com DTD proibido, `XmlResolver =
null` e limite de caracteres. A primeira implementação:

- reconhece NF-e/NFC-e pelo namespace e pela raiz, sem confiar na extensão;
- mascara CNPJ/CPF, chave e protocolo;
- limita a tabela visual a 200 itens;
- mostra identificação, participantes, totais, protocolo, transporte, produtos e pagamentos;
- declara que a situação veio do XML e não corresponde a uma consulta à SEFAZ;
- usa o mesmo componente visual nos portais do escritório e do cliente.

Eventos de NF-e usam o mesmo contrato e mostram identificação, NF-e relacionada, autor, detalhes
declarados e retorno presente no arquivo. A tela não transmite o evento, não altera a nota e não
confirma a situação na SEFAZ.

A NFS-e nacional reutiliza o componente visual para identificação, prestador, tomador, serviço,
tributação municipal e totais. A tela não substitui o DANFS-e, não consulta o Ambiente de Dados
Nacional e não representa validação fiscal.

O CT-e reutiliza a mesma autorização e organiza identificação, percurso, emitente, remetente,
expedidor, recebedor, destinatário, carga, valores, tributação declarada, protocolo e documentos
fiscais relacionados. A variante de impressão `cte` permanece uma representação operacional: não
substitui DACTE, assinatura digital, validação específica do modal ou consulta à SEFAZ.

O MDF-e também reutiliza a autorização e apresenta percurso, veículo, condutores, locais de
descarregamento, totais e documentos fiscais declarados. A variante `mdfe` é uma representação
operacional imprimível: não substitui DAMDFE, não encerra o manifesto, não valida o modal e não
consulta a SEFAZ.

O AFD reutiliza o componente autorizado e apresenta resumo, marcações e eventos com identificadores
mascarados. A variante `afd` limita tabelas a 200 linhas e é uma representação operacional: não
substitui AFD, AEJ, espelho de ponto ou validação de assinatura.

### Impressão das visualizações

As duas Razor Pages carregam `business-file-preview.js`, que associa o comando compartilhado
**Imprimir / salvar em PDF** a `window.print()`. Não existe endpoint de geração, armazenamento ou
download de um novo artefato: a impressão acontece no navegador depois que o fluxo normal já
autorizou e montou a projeção mascarada.

O bloco `@media print` de `app.css` remove navegação e ações, usa A4 retrato e transforma os cartões
responsivos em uma grade tabular compacta de duas colunas. Uma NFS-e comum deve caber em uma página;
tabelas extensas podem quebrar entre páginas repetindo o cabeçalho para não sacrificar a leitura.
As regras de impressão vêm depois do breakpoint móvel e redefinem explicitamente as colunas, pois a
largura física do A4 também pode ativar media queries de tela estreita no navegador.

Essa composição adota a densidade e a organização em blocos do DANFS-e como referência de
usabilidade, mas não declara conformidade com a Nota Técnica SE/CGNFS-e nº 008 v1.02. O visualizador
mascara identificadores, não produz o QR Code de consulta e não contém todos os campos obrigatórios
do documento auxiliar oficial. Como a ação pertence às páginas genéricas, todo novo
`IBusinessFilePreviewBuilder` recebe impressão sem condicionais por formato.

`BusinessFilePreview.PrintVariant` permite que um construtor selecione somente a composição visual
necessária, sem ramificações por formato nas Razor Pages. A variante `nfe` transforma as seções em
faixas horizontais, distribui campos em quatro colunas e mantém produtos em uma tabela de largura
total, seguindo a hierarquia familiar do DANFE. Ela não declara conformidade com o MOC 7.0: chave,
código de barras, consulta, campos obrigatórios e autorização continuam fora desta projeção.

Novos formatos devem adicionar outro `IBusinessFilePreviewBuilder`; não devem acrescentar
condicionais específicos às páginas.

## Reanálise versionada

`ReanalyzeBusinessFileHandler` autoriza o membro interno, valida cliente, escritório e propriedade
do arquivo e chama `BusinessFile.QueueForReanalysis`. Apenas estados terminais (`Completed`,
`Unsupported` e `Failed`) podem voltar para `Queued`; itens recebidos, enfileirados ou em
processamento são rejeitados para evitar execução concorrente.

O processamento reutiliza `StorageKey` e SHA-256 do original. Uma nova `BusinessFileAnalysis` e
novos achados são acrescentados; análises anteriores permanecem imutáveis. Como o modelo relacional
já possuía a relação um-para-muitos, este incremento não exige migration.

## Persistência

A migration `202610200001_AddBusinessFiles` cria arquivos, análises, achados e artefatos.
O índice único `OfficeId + ClientId + Sha256` impede duplicidade do mesmo conteúdo para o cliente.
O `DbContext` rejeita exclusão do original e alteração de identidade, hash, armazenamento, autoria
ou data de criação. Achados e artefatos também são acrescentáveis.

## Segurança

- original preservado em volume Docker;
- nome original nunca é usado como caminho;
- extensões aceitas são explícitas;
- conteúdo com byte nulo é rejeitado nesta fase textual;
- XML usa `DtdProcessing.Prohibit`, `XmlResolver = null` e limite de caracteres;
- adaptadores não acessam rede;
- mensagens de falha são sanitizadas;
- o escritório valida a associação do membro antes de operar;
- o portal exige contato ativo vinculado ao cliente autenticado;
- listagem e download validam propriedade antes de acessar o armazenamento;
- arquivos reais permanecem proibidos até o piloto.

## Próximas implementações

1. regras estruturais e fiscais adicionais somente quando houver especificação homologada;
2. filtros da linha do tempo unificada e análise de documentos existentes;
3. métricas externas e alertas para a fila distribuída;
4. API operacional;
5. ampliar eventos suportados sobre a fundação de relações fiscais;
6. novos visualizadores somente quando o adaptador correspondente for priorizado.


