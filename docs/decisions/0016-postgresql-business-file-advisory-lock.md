# ADR 0016 — Advisory lock PostgreSQL para a fila de arquivos

## Estado

Aceita em 30 de outubro de 2026.

## Contexto

O estado `Queued` no PostgreSQL já mantém a fila de arquivos após reinícios, mas a primeira versão
permitia somente uma instância da aplicação. Duas réplicas podiam consultar o mesmo identificador
antes que uma delas persistisse a transição de estado. Upload individual, reanálise síncrona e
worker também precisam obedecer à mesma exclusão.

Adicionar colunas de lease exigiria token, expiração, renovação e recuperação de claims vencidos.
Manter uma transação aberta durante a leitura e análise do arquivo prolongaria locks de linha e
misturaria processamento externo com a unidade de trabalho do EF Core.

## Decisão

Usar advisory lock de sessão do PostgreSQL por arquivo:

- a chave de 64 bits deriva de SHA-256 sobre namespace fixo e `BusinessFileId`;
- cada tentativa usa conexão dedicada e `pg_try_advisory_lock`, sem espera bloqueante;
- worker, upload individual e reanálise passam pelo mesmo provedor antes de analisar;
- falha em obter a trava devolve o snapshot atual sem criar outra análise;
- `DisposeAsync` executa `pg_advisory_unlock`; perda ou encerramento da conexão também libera a
  trava no servidor;
- `BusinessFileProcessingCoordinator` permanece para serialização dentro de cada instância;
- `Queued` continua sendo a fila durável e não há nova tabela, migration ou broker.

## Consequências

- múltiplas réplicas não processam simultaneamente o mesmo arquivo;
- uma interrupção não deixa lease persistente que precise expirar;
- arquivos diferentes podem ser processados por réplicas diferentes;
- o claim depende da disponibilidade do PostgreSQL, que já é dependência obrigatória;
- a fila ainda não possui prioridade dinâmica, paralelismo configurável, métricas externas ou
  alertas;
- os originais precisam estar em armazenamento acessível por todas as réplicas antes de expansão
  horizontal em produção.
