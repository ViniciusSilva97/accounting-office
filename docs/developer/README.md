# Guia do desenvolvedor

**Versão do documento:** 0.2  
**Estado:** fundação .NET em desenvolvimento na branch `migration/dotnet`

## Decisões vigentes

- plataforma-alvo: .NET 10 LTS, ASP.NET Core e Entity Framework Core;
- banco: PostgreSQL;
- arquitetura: monólito modular;
- execução e implantação: Docker;
- produto: web e integration-first;
- licença: proprietária, restrita ao uso interno da entidade autorizada;
- documentação: usuário, desenvolvedor e IA fazem parte da definição de pronto.

## Estrutura implementada

```text
src/
├── AccountingOffice.Domain/
├── AccountingOffice.Application/
├── AccountingOffice.Infrastructure/
└── AccountingOffice.Api/
tests/
├── AccountingOffice.DomainTests/
└── AccountingOffice.IntegrationTests/
```

- `Domain`: entidades, invariantes, autorização e eventos de domínio;
- `Application`: comandos, consultas, portas e orquestração transacional;
- `Infrastructure`: EF Core, PostgreSQL, repositórios e migrações;
- `Api`: endpoints HTTP, tratamento de erros e health checks.

O domínio não referencia EF Core ou ASP.NET Core. Não existe repositório genérico: cada porta
representa uma necessidade real do caso de uso.

## Docker como caminho oficial

O projeto deve ser executável por contêineres em desenvolvimento, testes, homologação e produção.
Instalação direta no host poderá existir apenas como apoio de diagnóstico, nunca como único caminho
documentado.

Requisitos para a implementação .NET:

- `Dockerfile` multi-stage;
- imagem de runtime menor que a imagem de build;
- processo sem privilégios de root;
- health checks para aplicação e dependências;
- configuração por ambiente, sem segredo em imagem ou repositório;
- volumes explícitos somente para dados persistentes;
- serviços identificados por nome na rede do Compose;
- tags de imagem imutáveis em produção;
- Compose base e sobreposição específica de produção;
- migrações executadas de forma controlada;
- CI capaz de construir a imagem e executar testes em ambiente reproduzível.

## Executar a fundação .NET

```bash
cp .env.example .env
docker compose up --build
```

O arquivo `.env` é local e não deve ser versionado. A aplicação aceita somente dados fictícios.
O Compose inicia PostgreSQL, aplica a migração inicial e expõe a API na porta `8080`.

```bash
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

## Endpoints do primeiro fluxo

| Método | Rota | Finalidade |
| --- | --- | --- |
| `POST` | `/api/v1/setup` | criar o primeiro escritório e administrador |
| `POST` | `/api/v1/clients` | cadastrar cliente, responsável e seis tarefas |
| `GET` | `/api/v1/clients/{id}` | consultar o cliente e seu onboarding |
| `POST` | `/api/v1/clients/{id}/onboarding/{taskId}/complete` | concluir tarefa idempotentemente |
| `GET` | `/api/v1/clients/{id}/audit` | consultar eventos do cliente |

Exceto o setup, os endpoints exigem temporariamente `X-Actor-Id`. Isso não é autenticação e será
substituído por ASP.NET Core Identity antes do encerramento da v0.1. Enquanto isso, a API não pode
ser exposta à internet nem receber dados reais.

## Qualidade da fundação .NET

```bash
dotnet restore AccountingOffice.slnx
dotnet build AccountingOffice.slnx --configuration Release --no-restore
dotnet test AccountingOffice.slnx --configuration Release --no-build
docker build --tag accounting-office:dev .
```

A integração usa PostgreSQL real. Configure `TEST_DATABASE_CONNECTION` antes de executar os testes
fora da CI.

## Qualidade da referência Django

```bash
uv sync --dev
uv run ruff check .
uv run ruff format --check .
uv run python manage.py makemigrations --check --dry-run
uv run python manage.py check
uv run pytest --cov=apps --cov-fail-under=85
```

## Fluxo de contribuição

1. criar issue com critério de aceite;
2. trabalhar em branch curta;
3. atualizar código e testes;
4. avaliar as três trilhas documentais;
5. validar Docker e migrações afetadas;
6. abrir pull request preenchendo o checklist;
7. mesclar somente com CI aprovado.

## Documentação canônica

- roteiro: [`../roadmap-v1.md`](../roadmap-v1.md);
- política documental: [`../documentation-policy.md`](../documentation-policy.md);
- contexto de IA: [`../ai-context/current-state.md`](../ai-context/current-state.md);
- ADRs: [`../decisions`](../decisions);
- licença: [`../../LICENSE`](../../LICENSE).

## Dependências e licenças

Toda dependência deve ter origem, versão e licença compatíveis registradas. Uma licença de terceiro
não pode ser removida ou substituída pela licença proprietária do produto.

Dependências diretas introduzidas na fundação:

| Dependência | Uso | Licença verificada |
| --- | --- | --- |
| Entity Framework Core | persistência e migrações | MIT |
| Npgsql EF Core Provider | PostgreSQL | PostgreSQL License |
| xUnit.net | testes automatizados | Apache-2.0 |
| Microsoft.NET.Test.Sdk | execução de testes | MIT |
