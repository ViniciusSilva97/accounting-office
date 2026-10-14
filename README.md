# Accounting Office

Central operacional integrada para um escritório contábil virtual.

> **Uso restrito:** software proprietário destinado ao uso interno da entidade contábil parceira
> autorizada. Redistribuição, sublicenciamento e oferta a terceiros são proibidos. Consulte
> [`LICENSE`](LICENSE) e [`NOTICE.md`](NOTICE.md).

> **Decisão atual:** o produto será reconstruído em .NET. O código Django permanece como
> protótipo funcional e referência de comportamento durante a migração.

O roteiro oficial até a v1.0 está em [`docs/roadmap-v1.md`](docs/roadmap-v1.md). A decisão técnica
foi registrada na [`ADR 0002`](docs/decisions/0002-dotnet-platform.md).

## Documentação

- [Guia do usuário](docs/user/README.md)
- [Guia do desenvolvedor](docs/developer/README.md)
- [Contexto para IA](docs/ai-context/current-state.md)
- [Política de documentação](docs/documentation-policy.md)
- [Roteiro até a v1.0](docs/roadmap-v1.md)

## Protótipo atual

A implementação Django validou o primeiro fluxo vertical:

1. autenticação da equipe;
2. cadastro de uma empresa cliente;
3. atribuição de responsável;
4. geração automática do checklist de implantação;
5. registro da ação na auditoria;
6. visualização em painel responsivo.

O catálogo de integrações já prevê Bling e sistemas contábeis brasileiros, mas não armazena credenciais nesta versão.

## Execução oficial com Docker

Docker é o caminho oficial de desenvolvimento, testes e implantação:

```bash
cp .env.example .env
docker compose up --build
```

## Execução auxiliar do protótipo sem Docker

```bash
uv sync --dev
uv run python manage.py migrate
uv run python manage.py bootstrap_office \
  --legal-name "Escritório Exemplo Ltda" \
  --trade-name "Escritório Exemplo" \
  --tax-id "00.000.000/0001-00" \
  --office-email "contato@example.com" \
  --admin-email "admin@example.com" \
  --admin-name "Administrador"
uv run python manage.py runserver
```

O comando solicita a senha sem exibi-la no terminal. Para automação controlada, aceite-a pela variável `DJANGO_BOOTSTRAP_PASSWORD`.

## Qualidade

```bash
uv run ruff check .
uv run ruff format --check .
uv run pytest --cov=apps
uv run python manage.py check
```

## Segurança

Esta fundação usa dados fictícios. Ela ainda não está autorizada para dados reais. Consulte `docs/product-plan.md` para os portões de produção.

## Garantia e responsabilidade

O sistema é ferramenta de apoio operacional e não substitui conferência profissional, sistemas
oficiais ou procedimentos de contingência. Garantias, suporte e limites de responsabilidade serão
definidos no contrato da entidade autorizada, observada a legislação aplicável.

