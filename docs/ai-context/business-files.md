# Contexto de IA — arquivos empresariais

## Estado após a PR #22 e na PR #24

A fundação relacional, a migration, o armazenamento local e os casos de uso estão implementados.
A PR #24 introduz `UnifiedFileIntakeHandler`, um único formulário em cada painel e uma linha do
tempo visual combinada. Os agregados `ClientDocument` e `BusinessFile` continuam separados.
XML genérico pode ser analisado de ponta a ponta. NF-e/NFC-e permanece na issue #20.

## Invariantes

- original imutável e identificado por SHA-256;
- índice idempotente por escritório, cliente e hash;
- reenvio do mesmo conteúdo retorna o registro original com `WasDuplicate = true`;
- isolamento obrigatório por escritório e cliente;
- portal exige contato ativo do cliente e nunca aceita um ClientId informado pelo navegador;
- autoria diferencia `OfficeMember` e `ClientContact`;
- a fachada decide apenas o destino e nunca replica regras dos agregados;
- PDF/imagem enviado diretamente pelo escritório é concluído e entregue ao cliente;
- a linha do tempo unificada é um modelo de apresentação, não um novo agregado;
- análise registra nome e versão do adaptador;
- ausência de adaptador é estado `Unsupported`;
- falha usa mensagem sanitizada, sem conteúdo integral;
- correção gera artefato derivado;
- XML assinado nunca é sobrescrito;
- DTD e entidades externas são proibidos;
- nenhum schema é baixado durante o processamento;
- IA pode explicar, mas não decidir correções fiscais.

## Próximo trabalho

Concluir filtros e ação de análise para arquivos existentes da issue #23. Depois adicionar fila
durável/lotes e implementar `NFeXmlHandler` versionado, schemas locais e metadados pesquisáveis
na issue #20.
