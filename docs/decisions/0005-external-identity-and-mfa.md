# ADR 0005 — Identidade externa, convite e MFA

**Data:** 16 de outubro de 2026  
**Status:** aceita

## Contexto

A v0.2 precisa abrir o portal para contatos dos clientes sem permitir que eles herdem permissões da
equipe ou escolham outro cliente pela requisição. A ativação também não pode depender de e-mail
transacional antes de existir uma integração de notificações confiável.

## Decisão

- distinguir identidades `OfficeMember` e `ClientContact` no ASP.NET Core Identity;
- vincular a identidade externa a um único escritório, cliente, contato e convite;
- gerar um token aleatório de 32 bytes, persistir somente seu SHA-256 e expirar em 24 horas;
- entregar o endereço uma única vez à equipe para envio manual por canal seguro;
- criar a conta inicialmente sem acesso ao portal;
- exigir validação TOTP antes de habilitar `PortalAccessEnabled`;
- emitir claims de cliente e contato no servidor e proibir IDs de escopo fornecidos pelo navegador;
- manter rotas internas sob `OfficeMember` e o portal sob `ClientPortal`;
- usar os provedores de autenticador e recuperação do ASP.NET Core Identity, sem nova dependência.

## Consequências

Senha isolada nunca libera o portal externo. A URL de convite e os códigos de recuperação passam a
ser segredos operacionais. Nesta etapa o cadastro do autenticador é manual, sem QR Code, e a entrega
do convite não é automatizada. MFA da equipe, recuperação administrativa, HTTPS obrigatório e os
demais portões de produção continuam pendentes; dados reais permanecem proibidos.
