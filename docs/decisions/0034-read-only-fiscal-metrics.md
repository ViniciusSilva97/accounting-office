# ADR0034 — Indicadores fiscais somente de consulta

- Estado: aceito para implementação incremental.
- Data: 24/11/2026 (America/Sao_Paulo).
- Acompanhamento: #208, dentro da #181.

## Contexto

A carteira fiscal já mantém competências, progresso, prazo e responsável. Precisamos visualizar
contagens consistentes sem supor horas, capacidade livre, autoria de liberação histórica ou
cumprimento de metas ainda não registradas. O SLA #204/PR #205 permanece independente.

## Decisão

Consulta por competência com carteira atual, identidade/perfil vigentes e agregação PostgreSQL.
LEFT JOIN mantém ativos/onboarding sem rotina; suspensos/encerrados só entram se houver rotina.
Contagens de abertas/concluídas e prazo usam estado atual e dia no fuso do escritório. Conclusão
percentual divide por iniciadas, com base vazia explícita. Não se classifica atraso de rotina concluída.

Uma agregação por responsável fornece os totais e a distribuição. Somente os grupos agregados
entram na memória; distribuição ordenada/paginada de 50 e totais vêm desse mesmo resultado.
A autorização é aplicada no SQL antes de contar, inclusive o perfil/estado atual do ator.

## Consequências

Nenhuma escrita, migration, worker, pacote ou alteração de Docker/armazenamento/recuperação.
Preserva V1, prazos, progresso, histórico e contratos anteriores. Build e testes locais pertinentes
com PostgreSQL real, HTTP, >=85% e guard async; CI remoto somente manual. Não se apresenta a
quantidade como produtividade, horas ou capacidade. SLA agregado e indicadores adicionais exigem
escopo próprio. Guia: [indicadores](../fiscal-metrics.md).

## Extensão de SLA — #210, 25/11/2026

O resumo de SLA usa os compromissos explícitos já integrados, na mesma agregação SQL. Somente
cumpridos/descumpridos entram na taxa; ausentes/pendentes/cancelados têm grupos próprios.
Não se inferem resultados de rotinas antigas nem se usa o relógio atual para reclassificar uma
liberação já registrada. Limite inclusivo e precisão do PostgreSQL são exercitados em teste.
Sem escrita, migration, pacote, worker ou alteração de Docker/armazenamento.
