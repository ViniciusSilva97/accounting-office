# Central de Arquivos e Validações

A fundação do módulo está associada às issues #19 e #21.

## Limites arquiteturais

- `BusinessFile` representa o original imutável e seu ciclo de processamento.
- `BusinessFileAnalysis` registra o adaptador e a versão usados.
- `BusinessFileFinding` descreve erro, aviso, informação, divergência ou sugestão.
- `BusinessFileArtifact` representa relatório, rascunho corrigido ou exportação derivada.
- `IBusinessFileHandler` isola cada formato e versão do motor comum.
- PostgreSQL continuará sendo a fonte de verdade.
- O armazenamento físico não é o registro de autorização: toda leitura deve validar escritório e
  cliente na aplicação.

## Estados

`Received → Queued → Processing → Completed | Unsupported | Failed`

Arquivos recebidos também podem iniciar processamento diretamente durante operações síncronas
controladas. Reprocessamentos futuros devem criar nova análise e manter as anteriores.

## Regras de segurança

- calcular SHA-256 por streaming;
- validar conteúdo sem confiar somente em nome ou MIME;
- proibir DTD e entidades externas em XML;
- impedir acesso à rede pelos adaptadores;
- aplicar limites de tamanho, profundidade e tempo;
- não registrar conteúdo integral em logs;
- armazenar mensagens de falha sanitizadas;
- preservar o original e criar artefatos derivados;
- testar isolamento por escritório e cliente.

## Próxima implementação

Persistir as quatro entidades, criar índices de idempotência, implementar armazenamento dedicado,
fila durável e casos de uso de envio, consulta e processamento. NF-e/NFC-e será o primeiro adaptador.
