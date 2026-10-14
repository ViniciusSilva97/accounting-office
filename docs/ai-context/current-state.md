# Estado atual para continuidade

**Data:** 14 de outubro de 2026  
**Versão:** `0.1.0-dev`

## Decisão central

O projeto é a central operacional do escritório contábil virtual. A plataforma-base foi alterada
para .NET 10 LTS, ASP.NET Core, Entity Framework Core e PostgreSQL. O código Django é um protótipo
de referência e não deve receber novos módulos de produto.

Continuamos integration-first: não devemos construir agora motores oficiais de contabilidade,
folha ou fiscal. Esses processos serão executados por sistemas brasileiros especializados e
integrados à nossa plataforma.

## Implementado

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

Criar a branch `migration/dotnet`, iniciar a solução .NET e portar o fluxo escritório → usuário →
cliente → onboarding → auditoria. O módulo de solicitações será iniciado depois da equivalência do
primeiro fluxo.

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

