# ADR 0014 — Meilisearch como índice secundário da pesquisa global

**Estado:** aceita
**Data:** 23 de outubro de 2026

## Contexto

A pesquisa inicial de arquivos empresariais era limitada a um cliente e não incluía clientes,
solicitações nem documentos versionados. O escritório precisa localizar registros operacionais em
uma única experiência, com tolerância a erros de digitação e relevância, sem transformar o motor de
busca em fonte oficial dos dados.

## Decisão

Usar Meilisearch auto-hospedado como índice secundário e reconstruível. PostgreSQL permanece como
única fonte transacional de verdade.

- a aplicação acessa o Meilisearch somente pelo backend;
- a porta `7700` não é publicada pelo Compose;
- `OfficeId` e `ClientId` são filtros obrigatórios em todas as consultas;
- o navegador nunca recebe a chave mestra;
- originais PDF, imagem e XML não são copiados para o índice;
- senhas, MFA, tokens, comentários e descrições livres não são indexados;
- arquivos empresariais recebem somente vocabulário predefinido por formato; SHA-256, mensagens de
  achados, identificadores fiscais, contas, valores e transações não são indexados;
- alterações geram mensagens na outbox na mesma transação;
- um `BackgroundService` reprocessa a outbox e refaz a projeção existente ao iniciar;
- indisponibilidade do índice afeta somente a pesquisa;
- a imagem e o SDK usam versões fixadas.

## Consequências

A pesquisa ganha tolerância a erros e uma base comum para clientes, solicitações, documentos e
arquivos. Em contrapartida, passa a existir consistência eventual e mais um serviço operacional.
Falhas são repetidas com atraso crescente, e o comando `rebuild-search-index` permite reconstruir o
índice pelo PostgreSQL.

Alta disponibilidade do índice não é requisito desta fase: uma interrupção não bloqueia cadastros,
solicitações, uploads, análises ou downloads.
