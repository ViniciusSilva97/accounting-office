# Accounting Office

Central operacional integrada para um escritório contábil virtual.

> **Uso restrito:** software proprietário destinado ao uso interno da entidade contábil parceira
> autorizada. Redistribuição, sublicenciamento e oferta a terceiros são proibidos. Consulte
> [`LICENSE`](LICENSE) e [`NOTICE.md`](NOTICE.md).

> **Decisão atual:** a implementação .NET é a fonte de verdade ativa. A equivalência da v0.1 foi
> documentada; o código Django permanece somente como referência histórica.

O roteiro oficial até a v1.0 está em [`docs/roadmap-v1.md`](docs/roadmap-v1.md). A decisão técnica
foi registrada na [`ADR 0002`](docs/decisions/0002-dotnet-platform.md).

## Documentação

- [Guia do usuário](docs/user/README.md)
- [Guia do desenvolvedor](docs/developer/README.md)
- [Contexto para IA](docs/ai-context/current-state.md)
- [Política de documentação](docs/documentation-policy.md)
- [Roteiro até a v1.0](docs/roadmap-v1.md)
- [Evidência de equivalência da v0.1](docs/equivalence-v0.1.md)

## Fundação .NET atual

A primeira fatia vertical já existe em .NET 10:

- domínio sem dependência de banco ou interface;
- casos de uso para inicialização do escritório, cadastro de cliente e onboarding;
- EF Core com PostgreSQL e migração inicial;
- ASP.NET Core Identity, sessão por cookie e políticas por papel/escritório;
- API e interface web mínima para configuração, login, clientes e onboarding;
- contatos internos por cliente, com papéis, validação e auditoria;
- identidade externa vinculada ao contato, convite descartável e MFA obrigatório no portal;
- QR Code TOTP local, acesso por código de recuperação e troca protegida do autenticador;
- recuperação de senha por link temporário, revogação de sessão e comando administrativo restrito;
- solicitações do portal com triagem, comentários, aprovação formal e histórico acrescentável;
- documentos com upload seguro, classificação, versões imutáveis e entrega pelo portal;
- portal básico isolado por claims de cliente e contato, sem seletor de empresa na requisição;
- auditoria acrescentável protegida contra alteração e exclusão pela aplicação;
- testes de domínio, arquitetura e integração, com cobertura mínima de 85%;
- imagem Docker multi-stage executada sem privilégios de root;
- health checks de processo e PostgreSQL.

A identidade do ator agora é obtida exclusivamente das claims emitidas no login. O portal externo
já exige MFA, mas a aplicação ainda não está autorizada para dados reais nem deve ser exposta à
internet: MFA da equipe, HTTPS obrigatório, gestão de segredos, backup/restauração, observabilidade
e homologação de segurança continuam pendentes.

## Referência Django

A implementação Django validou o primeiro fluxo vertical:

1. autenticação da equipe;
2. cadastro de uma empresa cliente;
3. atribuição de responsável;
4. geração automática do checklist de implantação;
5. registro da ação na auditoria;
6. visualização em painel responsivo.

O catálogo de integrações já prevê Bling e sistemas contábeis brasileiros, mas não armazena
credenciais nesta versão.

## Execução oficial com Docker

Docker é o caminho oficial de desenvolvimento, testes e implantação:

```bash
cp .env.example .env
docker compose up --build
```

A aplicação fica disponível em `http://localhost:8080`. No primeiro acesso, abra `/setup`, crie o
escritório com dados fictícios e entre em `/account/login`. Verificações operacionais:

```bash
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

## Execução auxiliar do protótipo Django sem Docker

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

## Qualidade da implementação .NET

```bash
dotnet restore AccountingOffice.slnx
dotnet build AccountingOffice.slnx --configuration Release --no-restore
dotnet test AccountingOffice.slnx --configuration Release --no-build
docker build --tag accounting-office:dev .
```

## Qualidade da referência Django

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

