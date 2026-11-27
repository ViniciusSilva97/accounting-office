# Validação local e GitHub Actions manual

Por decisão do responsável (#206), enviar commits e abrir PRs não dispara o workflow CI.
A execução padrão é local. Os testes continuam automatizados: os comandos os executam na
máquina de desenvolvimento, sem usar os servidores do GitHub Actions.

## Requisitos e evidência

Use .NET 10, PostgreSQL 17 e Meilisearch compatíveis com o workflow. Para testes de navegador,
use Node 22, Chrome e dependências de tests/browser. Scripts shell/Docker exigem Linux ou WSL2,
Bash, Python 3, Docker Engine/Compose e FFmpeg/ffprobe conforme o workflow.

TEST_DATABASE_CONNECTION deve apontar para um banco descartável exclusivo de testes: a suíte
recria dados. Nunca aponte para o banco de operação. Configure também TEST_MEILI_URL e
TEST_MEILI_MASTER_KEY de uma instância descartável, sem misturar índices reais.

As fábricas HTTP de testes usam a porta e o banco de TEST_DATABASE_CONNECTION também no DbContext. Antes de recriar o banco, conferem a conexão efetiva. O teste dirigido de recuperação indica separadamente a conexão do destino restaurado.

Registre na PR o commit/fonte validada, comandos, resultados, cobertura e o que ficou pendente.
Mantenha cobertura global mínima de 85% e o guard async. Migrações, permissões e recuperação
continuam fazendo parte da validação pertinente. Ausência de check remoto não equivale a sucesso.

## Comandos .NET

Na raiz do repositório, com as variáveis de teste configuradas:

```bash
dotnet restore AccountingOffice.slnx
dotnet build AccountingOffice.slnx --configuration Release --no-restore
dotnet test AccountingOffice.slnx --configuration Release --no-build --collect:"XPlat Code Coverage" --settings tests/coverage.runsettings --results-directory TestResults/local-validation
dotnet run --project tools/AccountingOffice.Coverage --configuration Release --no-build -- TestResults/local-validation --minimum 85 --verify-async
```

Use uma pasta de resultados limpa/exclusiva para cada revisão; não misture relatórios antigos.
O cenário de restauração dirigido aparece como dependente de harness na suíte normal: esse
Skip não comprova recuperação. Execute o harness abaixo para obter a evidência correspondente.

## Demais verificações pertinentes

| Área | Comando ou procedimento |
| --- | --- |
| Frontend | npm ci --prefix tests/frontend e npm test --prefix tests/frontend |
| WebRTC/gravação no Chrome | npm ci --prefix tests/browser e npm test --prefix tests/browser |
| Agendamento de cópias | bash tests/compose-backup-schedule-tests.sh |
| Preparação de vídeo | python3 -m unittest discover -s tests -p 'test_video_environment.py' -v |
| Decoder no host | bash tests/recording-media-smoke.sh |
| Imagem | docker build --tag accounting-office:validation . |
| Decoder/permissões dentro da imagem | Executar o bloco "Validar decoder real e avisos na imagem sem root" do workflow, usando a imagem local |
| HTTPS/TURN | bash tests/video-environment-smoke.sh |
| Backup/restauração isolada | bash tests/compose-backup-smoke.sh accounting-office:validation |
| Gravações, permissões, remoções e quota | bash tests/recording-restore-smoke.sh accounting-office:validation |

Os comandos completos e versões de referência continuam em
[.github/workflows/ci.yml](../.github/workflows/ci.yml). Scripts de smoke usam ambientes de teste
isolados; não substituir seus projetos/volumes por recursos de operação.

## Execução remota opcional

No GitHub: Actions → CI → Run workflow. Escolha explicitamente a branch ou tag que quer validar.
workflow_dispatch mantém os mesmos jobs e pode consumir franquia ou gerar cobrança conforme
orçamento da conta. Deixá-lo manual não autoriza aumentar limite de gastos.

Branches antigas precisam incorporar esta configuração antes de receber novos commits para
que seu próprio gatilho push antigo deixe de existir. Integre/rebase a main atual antes de
prosseguir nelas; não restaure acidentalmente os gatilhos automáticos.

Esta mudança de gatilhos/documentação é validada por comparação estrutural do YAML e preservação
dos jobs. Ela não dispensa testes de mudanças funcionais. A PR #205 acrescenta recuperação nativa com PostgreSQL e arquivos reais para validar SLA e
histórico; ver [procedimento](native-recovery-validation.md). Resultado nativo não comprova
construção da imagem nem homologação dos containers. Esses aceites de implantação são separados
da evidência funcional local e permanecem identificados, sem presumir produção aprovada.
