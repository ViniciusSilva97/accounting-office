# ADR 0007 — Colaboração e aprovação nas solicitações

- **Estado:** aceita
- **Data:** 18 de outubro de 2026

## Contexto

Uma solicitação precisa concentrar a conversa entre cliente e escritório e registrar decisões que
autorizam a continuidade do trabalho. Mensagens editáveis ou uma aprovação representada apenas por
mudança de estado perderiam contexto e dificultariam demonstrar quem decidiu, quando e sobre qual
descrição.

## Decisão

Comentários e decisões serão atividades acrescentáveis de `ServiceRequest`. A atividade armazena
tipo do ator, ID do ator, tipo do evento, estados anterior e atual, texto opcional e instante. A
proteção existente no `DbContext` rejeita alteração ou exclusão depois da persistência.

A aprovação também possui estado resumido na solicitação: `NotRequested`, `Pending`, `Approved` ou
`Rejected`, com instantes de solicitação e decisão. A equipe abre a pendência com uma descrição e o
agregado muda para `WaitingClient`. Enquanto estiver pendente, a equipe pode ajustar prioridade ou
prazo mantendo esse estado, mas não pode encerrar nem avançar a solicitação. Um contato ativo do
cliente decide uma única vez e a solicitação retorna a `InProgress`.

Todos os casos de uso derivam o ator da sessão. Rotas do portal não recebem `clientId`; rotas
internas repetem a autorização do membro contra o cliente e confirmam que a solicitação pertence ao
mesmo escritório e cliente.

## Consequências

- o histórico permite reconstruir a conversa e a decisão sem sobrescrever registros;
- a descrição aprovada fica vinculada ao evento que abriu a pendência;
- rejeição não encerra o atendimento e permite nova rodada de trabalho e aprovação;
- o texto é visível às duas partes e, nesta fase, não deve conter dados reais ou segredos;
- comentários internos privados, menções, anexos e assinatura eletrônica permanecem fora desta
  decisão e exigirão regras próprias.

