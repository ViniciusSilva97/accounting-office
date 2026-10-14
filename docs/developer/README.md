# Guia do desenvolvedor

**Versão do documento:** 0.1  
**Estado:** protótipo Django em migração para .NET

## Decisões vigentes

- plataforma-alvo: .NET 10 LTS, ASP.NET Core e Entity Framework Core;
- banco: PostgreSQL;
- arquitetura: monólito modular;
- execução e implantação: Docker;
- produto: web e integration-first;
- licença: proprietária, restrita ao uso interno da entidade autorizada;
- documentação: usuário, desenvolvedor e IA fazem parte da definição de pronto.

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

## Protótipo atual com Docker

```bash
cp .env.example .env
docker compose up --build
```

O arquivo `.env` é local e não deve ser versionado. O protótipo aceita somente dados fictícios.

## Qualidade do protótipo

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
