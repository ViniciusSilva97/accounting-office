# Contexto de IA — arquivos empresariais

## Decisão atual

Implementar a issue #21 antes da issue #20. O motor comum usa agregados relacionais e adaptadores
versionados; não usa Event Sourcing completo.

## Invariantes

- original imutável e identificado por SHA-256;
- isolamento obrigatório por escritório e cliente;
- análise registra nome e versão do adaptador;
- ausência de adaptador é estado `Unsupported`;
- falha usa mensagem sanitizada, sem conteúdo integral;
- correção gera artefato derivado;
- XML assinado nunca é sobrescrito;
- nenhum schema é baixado durante o processamento;
- IA pode explicar, mas não decidir correções fiscais.

## Ordem de trabalho

1. domínio e contratos;
2. persistência, migrations e repositórios;
3. armazenamento e hash por streaming;
4. fila durável e pipeline;
5. API/interface mínima;
6. adaptador NF-e/NFC-e;
7. pesquisa por metadados no PostgreSQL.

Atualizar este arquivo, a documentação de usuário e a de desenvolvedor em cada incremento.
