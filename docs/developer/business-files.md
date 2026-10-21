# Central de Arquivos e Validações

A fundação do módulo está associada às issues #19 e #21 e à PR #22.

## Componentes implementados

- `BusinessFile`: original imutável, hash, proprietário e ciclo de processamento.
- `BusinessFileAnalysis`: adaptador, versão, duração e resultado.
- `BusinessFileFinding`: erro, aviso, informação, divergência ou sugestão.
- `BusinessFileArtifact`: relatório ou arquivo derivado separado do original.
- `IBusinessFileHandler`: contrato versionado por formato.
- `BusinessFileHandlerCatalog`: seleção determinística por prioridade.
- `LocalBusinessFileStorage`: gravação por streaming, limite, SHA-256 e chave aleatória.
- `GenericXmlBusinessFileHandler`: reconhecimento estrutural com DTD e entidades externas proibidos.

## Fluxo operacional atual

`upload → SHA-256 → idempotência → persistência → seleção do adaptador → análise → achados`

O upload individual é processado no mesmo caso de uso para permitir o teste vertical. O
`UploadBusinessFileHandler` possui entradas separadas para escritório e portal, mas compartilha
a mesma rotina de armazenamento, idempotência e análise. Listagem e download possuem autorização
específica para membro do escritório ou contato ativo do cliente. Antes da conclusão da issue #21,
lotes usarão uma fila durável e não bloquearão a requisição HTTP.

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

1. testes integrados adicionais e processamento em lote;
2. fila durável e retomada de itens interrompidos;
3. API operacional;
4. adaptador NF-e/NFC-e da issue #20;
5. pesquisa por metadados normalizados.
