# ADR 0012 — Estado relacional com histórico acrescentável

**Estado:** aceita  
**Data:** 19 de outubro de 2026

## Contexto

Solicitações e documentos precisam apresentar uma linha do tempo confiável, semelhante à de
plataformas colaborativas, preservando autoria, instante e alterações relevantes. Foi avaliada a
adoção de Event Sourcing completo para obter essa rastreabilidade.

Event Sourcing tornaria os eventos a fonte de verdade e exigiria projeções, reconstrução,
versionamento permanente de contratos, snapshots, tratamento de consistência eventual e uma
estratégia adicional para retenção e anonimização. O volume, a equipe e os requisitos atuais não
demonstram benefício proporcional a essa complexidade antes da v1.0.

## Decisão

PostgreSQL e os agregados persistidos pelo Entity Framework Core continuarão sendo a fonte do
estado atual. Alterações operacionais relevantes produzirão registros acrescentáveis próprios de
cada domínio, protegidos contra alteração e exclusão pela aplicação.

Documentos manterão versões imutáveis. Vínculos entre solicitações e documentos serão relações
muitos-para-muitos com desvinculação lógica: o vínculo deixa de ficar ativo, mas sua criação,
autoria e encerramento permanecem armazenados. A linha do tempo da solicitação também registra o
documento relacionado.

Domain Events, identificadores de correlação e Outbox poderão ser adicionados quando integrações
assíncronas justificarem essas estruturas. Isso não altera a fonte de verdade relacional.

## Consequências

- consultas do estado atual continuam simples e transacionais;
- histórico e versões oferecem rastreabilidade sem reconstruir agregados;
- vínculo e desvínculo não apagam documentos nem eventos anteriores;
- eventos não podem conter senhas, tokens, códigos MFA ou conteúdo desnecessário dos arquivos;
- Event Sourcing completo só será reavaliado diante de um requisito comprovado de reconstrução
  temporal integral, escala ou integração que não seja atendido por este modelo;
- uma eventual adoção futura deve começar por prova de conceito isolada, sem converter todos os
  módulos automaticamente.

