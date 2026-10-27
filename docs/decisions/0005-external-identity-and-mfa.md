# ADR 0005 — Identidade externa, convite e MFA

**Data:** 16 de outubro de 2026; emendada em 17 de outubro de 2026  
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
- usar os provedores de autenticador e recuperação do ASP.NET Core Identity;
- gerar o QR Code `otpauth://` localmente com QRCoder, sem revelar a chave a serviço externo;
- permitir recuperação de uso único e gestão autenticada dos códigos e do aplicativo autenticador;
- exigir senha e TOTP atual para regeneração ou troca e bloquear o portal durante novo cadastro.

## Consequências

Senha isolada nunca libera o portal externo. A URL de convite, o QR Code, a chave e os códigos de
recuperação são segredos operacionais. O cadastro aceita QR Code local ou chave manual; a entrega do
convite não é automatizada. A regeneração invalida códigos anteriores e a troca do autenticador
revoga o acesso até a nova confirmação. MFA da equipe, recuperação administrativa, HTTPS
obrigatório e os demais portões de produção continuam pendentes; dados reais permanecem proibidos.

