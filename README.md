# Accounting Office

Central operacional integrada para um escritório contábil virtual.

> **Uso restrito:** software proprietário destinado ao uso interno da entidade contábil parceira
> autorizada. Redistribuição, sublicenciamento e oferta a terceiros são proibidos. Consulte
> [`LICENSE`](LICENSE) e [`NOTICE.md`](NOTICE.md).

> **Decisão atual:** a implementação .NET é a única fonte de verdade ativa. O protótipo Django foi
> removido do diretório principal após a equivalência da v0.1 e permanece recuperável no histórico
> Git e na branch `archive/django-v0.1-final`.

O roteiro oficial até a v1.0 está em [`docs/roadmap-v1.md`](docs/roadmap-v1.md). A decisão técnica
foi registrada na [`ADR 0002`](docs/decisions/0002-dotnet-platform.md).

## Documentação

- [Guia do usuário](docs/user/README.md)
- [Guia do desenvolvedor](docs/developer/README.md)
- [Contexto para IA](docs/ai-context/current-state.md)
- [Padrão visual e de navegação](docs/padrao-design.md)
- [Política de documentação](docs/documentation-policy.md)
- [Roteiro até a v1.0](docs/roadmap-v1.md)
- [Estado, prioridades e plano mestre](docs/project-status.md)
- [Evidência de equivalência da v0.1](docs/equivalence-v0.1.md)

## Consolidação e manutenção

A revisão de 14/11/2026 organiza cobertura async, cenários independentes, mapeamentos EF,
fronteiras da API e snapshots fiscais em PRs pequenas e encadeadas. O estado e a ordem de
integração estão no [contexto de continuidade](docs/ai-context/current-state.md#continuidade-após-revisão-de-arquitetura--14112026).
As convenções estão no [guia do desenvolvedor](docs/developer/README.md#convenções-de-manutenção).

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
- solicitações do portal com triagem, comentários, menções internas, aprovação formal e histórico acrescentável;
- vínculo rastreável entre solicitações e documentos, visível nas duas áreas;
- documentos com upload seguro, classificação, versões imutáveis e entrega pelo portal;
- painel operacional com solicitações atrasadas, itens aguardando cliente e documentos para análise;
- notificações internas persistentes para novas ações do cliente, com leitura individual;
- painel do cliente com solicitações ativas, respostas pendentes e situação dos documentos;
- portal isolado por claims de cliente e contato, sem seletor de empresa na requisição;
- auditoria acrescentável protegida contra alteração e exclusão pela aplicação;
- testes de domínio, arquitetura e integração, com cobertura mínima de 85%;
- imagem Docker multi-stage executada sem privilégios de root;
- health checks de processo e PostgreSQL;
- pesquisa global por clientes, solicitações, documentos e arquivos com Meilisearch reconstruível.

A identidade do ator agora é obtida exclusivamente das claims emitidas no login. O portal externo
já exige MFA, mas a aplicação ainda não está autorizada para dados reais nem deve ser exposta à
internet: MFA da equipe, HTTPS obrigatório, gestão de segredos, backup/restauração, observabilidade
e homologação de segurança continuam pendentes.

## Execução oficial com Docker

Docker é o caminho oficial de desenvolvimento, testes e implantação:

```bash
cp .env.example .env
# substitua MEILI_MASTER_KEY por uma chave aleatória com pelo menos 32 caracteres
docker compose up --build
```

A aplicação fica disponível em `http://localhost:8080`. No primeiro acesso, abra `/setup`, crie o
escritório com dados fictícios e entre em `/account/login`. Verificações operacionais:

```bash
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

O Meilisearch fica somente na rede interna do Compose. A aplicação continua funcional quando a
pesquisa estiver indisponível. Para reconstruir o índice a partir do PostgreSQL:

```bash
docker compose run --rm web rebuild-search-index
```

## Qualidade da implementação .NET

```bash
dotnet restore AccountingOffice.slnx
dotnet build AccountingOffice.slnx --configuration Release --no-restore
dotnet test AccountingOffice.slnx --configuration Release --no-build \
  --collect:"XPlat Code Coverage" \
  --settings tests/coverage.runsettings \
  --results-directory TestResults
dotnet run --project tools/AccountingOffice.Coverage --configuration Release --no-build -- TestResults --minimum 85 --verify-async
docker build --tag accounting-office:dev .
```

## Segurança

Esta fundação usa dados fictícios. Ela ainda não está autorizada para dados reais. Consulte `docs/product-plan.md` para os portões de produção.

## Garantia e responsabilidade

O sistema é ferramenta de apoio operacional e não substitui conferência profissional, sistemas
oficiais ou procedimentos de contingência. Garantias, suporte e limites de responsabilidade serão
definidos no contrato da entidade autorizada, observada a legislação aplicável.

## Histórico das gravações em homologação local

A agenda oferece histórico, reprodução/download autorizados e liberação individual por
contato. Gravações Ready anteriores são reutilizadas. A remoção confirmada e a retenção opt-in
foram implementadas; exclusão automática fica desligada por padrão.
Guia: [remoção, retenção e quota](docs/recording-retention.md).
Roteiro: [histórico de gravações](docs/recording-history.md).
