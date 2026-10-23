# Central de Arquivos e Validações

A fundação do módulo foi entregue pela PR #22 e a central unificada pela PR #24. A primeira
fatia especializada de NF-e/NFC-e está associada à issue #25.

## Componentes implementados

- `BusinessFile`: original imutável, hash, proprietário e ciclo de processamento.
- `BusinessFileAnalysis`: adaptador, versão, duração e resultado.
- `BusinessFileFinding`: erro, aviso, informação, divergência ou sugestão.
- `BusinessFileArtifact`: relatório ou arquivo derivado separado do original.
- `IBusinessFileHandler`: contrato versionado por formato.
- `BusinessFileHandlerCatalog`: seleção determinística por prioridade.
- `LocalBusinessFileStorage`: gravação por streaming, limite, SHA-256 e chave aleatória.
- `GenericXmlBusinessFileHandler`: reconhecimento estrutural com DTD e entidades externas proibidos.
- `NFeXmlBusinessFileHandler`: detecção de NF-e/NFC-e por conteúdo e metadados operacionais mascarados.

## Entrada unificada

`UnifiedFileIntakeHandler` classifica somente extensões explicitamente aceitas e delega para o
caso de uso existente:

- PDF/PNG/JPEG → `ClientDocument`;
- XML/TXT/CSV/OFX/AFD/AEJ/REM/RET → `BusinessFile`.

A fachada não mistura os agregados nem duplica suas regras. O portal deriva ClientId e ContactId
das claims; o escritório recebe o ClientId da rota e valida o membro. O título de documentos é
opcional na entrada e usa o nome seguro do arquivo como alternativa.

## Fluxo operacional do motor

`upload → SHA-256 → idempotência → persistência → seleção do adaptador → análise → achados`

O upload individual é processado no mesmo caso de uso para permitir o teste vertical. O
`UploadBusinessFileHandler` possui entradas separadas para escritório e portal, mas compartilha
a mesma rotina de armazenamento, idempotência e análise. As variantes `HandleWithResultAsync` e
`HandlePortalWithResultAsync` retornam `WasDuplicate`, permitindo que a interface confirme a
idempotência sem apresentar o envio como um novo arquivo. Listagem e download possuem autorização
específica para membro do escritório ou contato ativo do cliente. Antes da conclusão da issue #21,
lotes usarão uma fila durável e não bloquearão a requisição HTTP.

## Adaptador NF-e/NFC-e

O adaptador possui prioridade 100 e antecede o XML genérico, que permanece como fallback com
prioridade 10. A seleção exige o namespace `http://www.portalfiscal.inf.br/nfe` e raiz `NFe` ou
`nfeProc`; extensão e MIME não bastam. O modelo 55 resulta em `NF-e` e o modelo 65 em `NFC-e`.

A versão 1.0.0 do adaptador aceita o leiaute 4.00 para inspeção estrutural e extrai número, série,
data de emissão, chave mascarada, participantes mascarados, totais e protocolo. Versão não
suportada e modelo desconhecido viram achados estruturados. XSD, regras fiscais e consulta à
SEFAZ permanecem explicitamente fora desta fatia.

## Apresentação e horário

Os códigos dos achados permanecem estáveis na persistência e nas APIs, mas a interface usa
`BusinessFilePresentation` para exibir rótulos em português. Datas da linha do tempo são
convertidas por `OfficeTimeZoneResolver` a partir do fuso IANA salvo em `Office.Timezone`; a UI
não usa `DateTimeOffset.ToLocalTime()`, pois o contêiner Docker opera em UTC. A emissão da NF-e é
formatada pelo adaptador preservando a data e hora declaradas no XML.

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

## Pesquisa e paginação

`SearchBusinessFilesHandler` valida o membro interno e chama `Client.EnsureCanView` antes de
construir qualquer consulta. Datas civis recebidas pela interface são convertidas para um intervalo
UTC semiaberto usando `Office.Timezone`; assim, o filtro respeita o dia do escritório mesmo quando
o contêiner opera em UTC.

`BusinessFileRepository.SearchByClientAsync` aplica todos os filtros no PostgreSQL, calcula a
contagem e somente depois carrega a página solicitada. A ordenação usa `UpdatedAt DESC, Id DESC`
para permanecer determinística. Nome, formato e leiaute usam `ILIKE` com os caracteres curinga
escapados; SHA-256 aceita pesquisa por prefixo. Mensagens livres de achados e o conteúdo do arquivo
não participam da busca.

A migration `202610230001_AddBusinessFileSearchIndexes` acrescenta índices por
`ClientId + CreatedAt` e `ClientId + DetectedFormat + CreatedAt`. O índice existente por
`ClientId + Status + UpdatedAt` continua atendendo o estado. Pesquisa textual externa somente será
avaliada após medição real de volume e latência.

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

1. filtros da linha do tempo unificada de documentos e análise de documentos existentes;
2. testes integrados adicionais e processamento em lote;
3. fila durável e retomada de itens interrompidos;
4. API operacional;
5. validação XSD local e regras estruturais adicionais para NF-e/NFC-e;
6. persistência e pesquisa por metadados normalizados.

