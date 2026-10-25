# ADR 0014 — visualizações semânticas separadas da análise

## Contexto

Arquivos empresariais possuem formatos técnicos difíceis de interpretar diretamente. NF-e/NFC-e,
AFD, AEJ, OFX e CNAB precisam de apresentações diferentes, mas o original deve permanecer
imutável e os achados da análise precisam continuar reproduzíveis e auditáveis.

Persistir HTML ou misturar montagem visual ao adaptador de análise aumentaria o acoplamento,
permitiria divergência entre histórico e interface e ampliaria a superfície de conteúdo não
confiável.

## Decisão

Cada formato poderá fornecer um implementador versionado de
`IBusinessFilePreviewBuilder`. O catálogo escolhe o visualizador pelo conteúdo, namespace e
prioridade. O construtor retorna somente modelos neutros de seções, campos e tabelas; Razor é
responsável pela codificação e apresentação.

A visualização é construída de forma efêmera somente depois que
`DownloadBusinessFileHandler` autoriza escritório, cliente e arquivo. Ela não é persistida, não
altera o original e não substitui os resultados do `IBusinessFileHandler`.

A primeira implementação atende NF-e/NFC-e. A segunda reutiliza o contrato para eventos de NF-e,
começando por cancelamento. A terceira atende NFS-e de padrão nacional sem assumir compatibilidade
com leiautes municipais. Todas mascaram identificadores e mantêm DTD e resolução externa
desabilitados; a NF-e também limita produtos exibidos.

## Consequências

- novos formatos acrescentam construtores sem ramificações nas páginas;
- análise e visualização podem evoluir de maneira independente;
- não há migration nem novo artefato persistido;
- cada consulta relê o original autorizado, dentro do limite atual de 10 MB;
- a tela não representa validação fiscal, consulta à SEFAZ ou documento auxiliar oficial;
- visualizadores futuros devem possuir limites próprios de linhas, profundidade e tamanho.

