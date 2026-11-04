# ADR 0015 — Atendimento seguro antes do chat ao vivo

## Estado

Aceita em 26 de outubro de 2026.

## Contexto

Clientes precisam conversar com o escritório dentro do contexto da própria empresa, relacionando
solicitações e documentos sem expor conteúdo contábil em canais externos. Um chat ao vivo completo
também exigiria presença de atendentes, fila, distribuição concorrente, reconexão, capacidade,
SLA e infraestrutura de tempo real.

## Decisão

Entregar primeiro uma central assíncrona de atendimento no monólito:

- conversa sempre vinculada a escritório e cliente;
- mensagens e mudanças de estado em histórico acrescentável;
- referências opcionais, autorizadas e sem cópia, para solicitação e documento;
- notificações internas contendo apenas tipo e identificadores;
- estados de atenção entre escritório e cliente;
- responsável reservado no modelo para evolução da fila.

SignalR, presença, fila automática, transferência e limites simultâneos serão adicionados somente
após uso real do fluxo assíncrono. O WhatsApp será alternativa para solicitar contato, não fonte
oficial do histórico e não receberá documentos ou dados fiscais por mensagem pré-preenchida.

## Consequências

- o sistema entrega comunicação segura útil sem depender de Redis ou serviço externo;
- mensagens permanecem pesquisáveis e auditáveis dentro da autorização existente;
- solicitações operacionais não são confundidas com conversas gerais;
- o escritório ainda não promete atendimento imediato nem posição de fila;
- a futura camada de tempo real poderá projetar o mesmo agregado e banco como fonte de verdade.

## Evolução aprovada em 4 de novembro de 2026

O responsável confirmou a homologação do fluxo assíncrono. Está aprovada a evolução incremental
para notificações em tempo real, chat, PWA e Web Push, conforme [plano](../realtime-pwa-plan.md).
A primeira implementação será a issue #85. Esta decisão não declara tais recursos entregues;
fila, presença, capacidade e transferência continuam dependentes de definição operacional.
