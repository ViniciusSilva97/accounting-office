# Estado atual para continuidade

**Data:** 16 de outubro de 2026  
**Versão:** `0.2.0-dev` — primeiro incremento em validação

## Decisão central

O projeto é a central operacional do escritório contábil virtual. A plataforma-base foi alterada
para .NET 10 LTS, ASP.NET Core, Entity Framework Core e PostgreSQL. O código Django é um protótipo
de referência e não deve receber novos módulos de produto.

Continuamos integration-first: não devemos construir agora motores oficiais de contabilidade,
folha ou fiscal. Esses processos serão executados por sistemas brasileiros especializados e
integrados à nossa plataforma.

## Implementado na referência Django

- Django 5.2, PostgreSQL, Docker e `uv`;
- escritório e usuário personalizado;
- papéis `ADMIN`, `ACCOUNTANT`, `ANALYST` e `VIEWER`;
- cliente PF/PJ e escopo serviços/comércio/misto;
- atribuição de acesso por cliente;
- serviço transacional de cadastro;
- seis tarefas automáticas de onboarding;
- conclusão de tarefas e ativação automática;
- auditoria imutável na camada de aplicação;
- catálogo de conectores sem armazenamento de segredo;
- login, painel, cadastro e detalhe do cliente;
- comando `bootstrap_office`;
- testes, lint, formatação e verificação de migrações.

## Implementado na fundação .NET

- solução .NET 10 separada em Domain, Application, Infrastructure e Api;
- objetos e regras de escritório, equipe, cliente, atribuição e onboarding;
- seis tarefas padrão e ativação após todas as obrigatórias;
- autorização por escritório, papel e atribuição;
- eventos de domínio convertidos em auditoria na mesma unidade de trabalho;
- proteção contra alteração e exclusão de auditoria pelo `DbContext`;
- EF Core, PostgreSQL e migração inicial;
- ASP.NET Core Identity vinculado ao membro da equipe;
- sessão por cookie, lockout e claims de membro, escritório e papel;
- políticas `OfficeMember` e `CanRegisterClients`;
- endpoints de setup, login, logout, lista, cadastro, consulta, conclusão e auditoria;
- Razor Pages para setup, login, lista, cadastro, detalhe e onboarding;
- health checks `live` e `ready`;
- Dockerfile multi-stage, usuário sem privilégios e Compose;
- testes de domínio e integração com PostgreSQL;
- testes de arquitetura que protegem as dependências entre camadas;
- fluxo HTTP completo, incluindo formulários Razor com antiforgery, ativação e auditoria;
- cobertura Cobertura consolidada de 93,0%, com bloqueio mínimo de 85%;
- CI com compilação, testes .NET, testes Django e construção da imagem Docker.

## Primeiro incremento da v0.2

- contatos internos vinculados ao agregado `Client`;
- papéis de contato: titular, financeiro, recursos humanos, operacional e outro;
- e-mail normalizado e único dentro de cada cliente;
- autorização reaproveitada por escritório, papel e atribuição;
- evento `ClientContactAdded` e auditoria `client.contact_added` sem PII nos metadados;
- persistência EF Core e migração `202610160002_AddClientContacts`;
- endpoint `POST /api/v1/clients/{id}/contacts` e formulário na página do cliente;
- testes de domínio e ampliação do fluxo HTTP integrado;
- nenhuma credencial ou acesso externo criado nesta etapa.

## Segurança e limitação consciente

`X-Actor-Id` foi removido. O ator vem das claims criadas pelo ASP.NET Core Identity, com vínculo
único a `TeamMember`. Dados reais, exposição pública e piloto permanecem proibidos até MFA, HTTPS
obrigatório, cofre de segredos, backup/restauração, observabilidade, análise de ameaças e teste de
isolamento serem implementados e homologados.

## Planejamento vigente

- roteiro principal: `docs/roadmap-v1.md`;
- decisão de plataforma: `docs/decisions/0002-dotnet-platform.md`;
- primeiro objetivo: equivalência do fluxo vertical na nova plataforma;
- arquitetura inicial: monólito modular com componentes compartilhados apenas quando estáveis.
- Docker é obrigatório em desenvolvimento, testes, homologação e produção;
- toda mudança avalia documentação de usuário, desenvolvedor e IA;
- o software é proprietário e limitado ao uso interno da entidade contábil autorizada;
- `LICENSE` é minuta e exige revisão jurídica antes do piloto;
- a finalidade interna exige repositório privado.

## Situação do protótipo Django

A matriz `docs/equivalence-v0.1.md` aprovou a substituição funcional. .NET é a única fonte de verdade
ativa. Django não recebe módulos e permanece somente como referência histórica até uma limpeza
separada, preservada pelo histórico Git.

## Próximo incremento recomendado

Após a validação do cadastro de contatos, implementar a identidade externa com MFA e testes de
isolamento entre clientes. Em seguida, iniciar solicitações e documentos usando apenas dados
fictícios. Os demais portões de `docs/security.md` continuam obrigatórios antes do piloto.

## Não fazer ainda

- OAuth real do Bling;
- transmissão ao eSocial;
- cálculos de folha ou impostos;
- lançamentos contábeis;
- IA com dados reais;
- armazenamento de certificados ou tokens no banco comum.
- novos módulos no protótipo Django;
- microsserviços antes de necessidade operacional comprovada;
- pacotes compartilhados sem reutilização real em mais de um projeto.
- redistribuir, sublicenciar ou oferecer o software a outra entidade;
- tratar o repositório como projeto de código aberto;
- publicar imagens de contêiner ou artefatos proprietários em registro público.

