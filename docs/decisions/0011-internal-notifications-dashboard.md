# ADR 0011 — Notificações internas persistentes e painel derivado

**Estado:** aceita  
**Data:** 18 de outubro de 2026

## Contexto

A equipe precisa perceber rapidamente novas ações do cliente e priorizar o trabalho sem abrir cada
cadastro. O incremento deve respeitar o isolamento já existente e evitar uma segunda cópia de
conteúdo potencialmente sensível.

## Decisão

Persistir uma notificação por membro com atribuição ativa ao cliente. O registro contém escritório,
destinatário, cliente, tipo, referência, criação e leitura. Títulos e links são produzidos pela
aplicação; comentários, descrições e nomes de arquivos permanecem apenas em seus agregados.

O painel interno é uma projeção consultada sob demanda a partir das solicitações, documentos e
notificações dos clientes acessíveis. Ele não cria uma tabela duplicada de pendências. Cada usuário
possui seu próprio estado de leitura, e somente o destinatário ativo pode alterá-lo.

Eventos contemplados nesta etapa:

- solicitação aberta pelo cliente;
- comentário do cliente;
- resposta a uma aprovação;
- documento enviado pelo portal.

## Consequências

- a entrega é transacional com a ação que originou a notificação;
- remover uma atribuição também remove o item da visão acessível, mesmo que o registro histórico
  permaneça no banco;
- o painel reflete o estado atual dos agregados sem sincronização adicional;
- notificações por e-mail, tempo real, menções e painel externo continuam fora deste incremento;
- crescimento de volume exigirá retenção ou arquivamento definido antes do piloto.

