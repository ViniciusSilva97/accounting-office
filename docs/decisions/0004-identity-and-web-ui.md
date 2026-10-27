# ADR 0004 — Identidade e interface web da v0.1

**Data:** 15 de outubro de 2026  
**Status:** aceita

## Contexto

A primeira fatia .NET identificava o ator por `X-Actor-Id`, suficiente apenas para validar casos de
uso em desenvolvimento. A v0.1 precisa de login real e uma interface mínima sem duplicar regras de
negócio entre API e páginas.

## Decisão

- usar ASP.NET Core Identity com `ApplicationUser` vinculado de forma única a `TeamMember`;
- emitir em servidor as claims de membro, escritório, nome e papel;
- autenticar navegador e API interna por cookie `HttpOnly` e `SameSite=Strict`;
- aplicar políticas `OfficeMember` e `CanRegisterClients` nos pontos de entrada;
- manter autorização de escritório e atribuição também no domínio/casos de uso;
- implementar a interface mínima com Razor Pages dentro de `AccountingOffice.Api`;
- fazer páginas e endpoints chamarem os mesmos handlers de aplicação;
- manter o setup anônimo apenas enquanto não existir membro da equipe;
- continuar proibindo dados reais até todos os portões de segurança serem homologados.

## Consequências

O cabeçalho de ator é eliminado e a identidade não pode ser escolhida pelo cliente. A interface
permanece simples, renderizada no servidor e com antiforgery nos formulários. Sessões existentes
carregam papel e vínculo nas claims; futuras alterações de permissão deverão invalidar o security
stamp ou exigir nova autenticação. MFA, criação de usuários, recuperação de senha e encerramento
global de sessões ficam para o endurecimento anterior ao piloto.

