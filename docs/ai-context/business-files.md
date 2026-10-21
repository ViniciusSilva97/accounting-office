# Contexto de IA — arquivos empresariais

## Estado na PR #22

A fundação relacional, a migration, o armazenamento local e os casos de uso estão implementados.
Escritório e portal do cliente podem enviar, listar e baixar arquivos dentro do mesmo histórico
isolado. XML genérico pode ser analisado de ponta a ponta. NF-e/NFC-e continua sendo a próxima
fatia específica, na issue #20.

## Invariantes

- original imutável e identificado por SHA-256;
- índice idempotente por escritório, cliente e hash;
- isolamento obrigatório por escritório e cliente;
- portal exige contato ativo do cliente e nunca aceita um ClientId informado pelo navegador;
- autoria diferencia `OfficeMember` e `ClientContact`;
- análise registra nome e versão do adaptador;
- ausência de adaptador é estado `Unsupported`;
- falha usa mensagem sanitizada, sem conteúdo integral;
- correção gera artefato derivado;
- XML assinado nunca é sobrescrito;
- DTD e entidades externas são proibidos;
- nenhum schema é baixado durante o processamento;
- IA pode explicar, mas não decidir correções fiscais.

## Próximo trabalho

Adicionar fila durável/lotes e completar testes integrados da issue #21. Depois implementar
`NFeXmlHandler` versionado, schemas locais e metadados pesquisáveis na issue #20.
