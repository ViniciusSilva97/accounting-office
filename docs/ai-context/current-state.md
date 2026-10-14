# Estado atual para continuidade

**Data:** 14 de outubro de 2026  
**Versão:** `0.1.0-dev` — primeira fatia .NET implementada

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

- branch `migration/dotnet` e issue da v0.1 criadas;
- solução .NET 10 separada em Domain, Application, Infrastructure e Api;
- objetos e regras de escritório, equipe, cliente, atribuição e onboarding;
- seis tarefas padrão e ativação após todas as obrigatórias;
- autorização por escritório, papel e atribuição;
- eventos de domínio convertidos em auditoria na mesma unidade de trabalho;
- proteção contra alteração e exclusão de auditoria pelo `DbContext`;
- EF Core, PostgreSQL e migração inicial;
- endpoints de setup, cadastro, consulta, conclusão e auditoria;
- health checks `live` e `ready`;
- Dockerfile multi-stage, usuário sem privilégios e Compose;
- testes de domínio e integração com PostgreSQL;
- CI com compilação, testes .NET, testes Django e construção da imagem Docker.

## Limitação consciente da fatia atual

`X-Actor-Id` identifica temporariamente o ator nos endpoints de desenvolvimento. Não é um mecanismo
de autenticação. Dados reais, exposição pública e piloto permanecem proibidos até ASP.NET Core
Identity, políticas e MFA serem implementados e testados.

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

## Próximo incremento recomendado

Concluir a v0.1 com ASP.NET Core Identity, autenticação, políticas de autorização e interface web
mínima para o fluxo já portado. Depois, adicionar testes de arquitetura e cobertura e comparar a
equivalência completa com o protótipo Django. O módulo de solicitações começa somente após esse
aceite.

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

