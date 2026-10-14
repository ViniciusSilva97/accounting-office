# Changelog

## Unreleased — migração .NET

- criada a solução .NET 10 em camadas Domain, Application, Infrastructure e Api;
- portado o fluxo escritório → equipe → cliente → onboarding → auditoria;
- adicionados EF Core, PostgreSQL e migração inicial;
- adicionados testes de domínio e integração com PostgreSQL;
- adicionados API mínima, health checks, Docker multi-stage e Compose;
- ampliada a CI para compilar, testar e construir a imagem .NET sem abandonar a validação Django;
- documentada a limitação temporária de identidade por `X-Actor-Id`.

## 0.1.0-dev — 2026-10-08

- redefinição do produto como central operacional integration-first;
- estrutura Django modular com PostgreSQL e Docker;
- usuários vinculados ao escritório e papéis iniciais;
- empresas clientes e atribuições de acesso;
- checklist automático de onboarding;
- conclusão de tarefas e ativação automática do cliente;
- auditoria acrescentável;
- catálogo de fornecedores de integração;
- painel web responsivo inicial;
- comando de bootstrap seguro;
- 13 testes automatizados e cobertura superior a 90%;
- pipeline de qualidade e integração contínua.

