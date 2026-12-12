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

## Validação dirigida da admissão com Docker Desktop

Na raiz do checkout a validar, abra o PowerShell com o Docker Desktop em modo de contêineres Linux.
O comando compila a aplicação e os testes com o SDK do Dockerfile. O PostgreSQL temporário é
recriado entre os cenários. O projeto tem nome próprio e não publica portas.

```powershell
git rev-parse --short HEAD
$admissionProject = "accounting-admission-$([guid]::NewGuid().ToString('N').Substring(0, 12))"
$admissionCompose = "tests/compose.admission-validation.yaml"
try {
    docker compose -p $admissionProject -f $admissionCompose up --build --exit-code-from admission-tests
    if ($LASTEXITCODE -ne 0) { throw "A validação da admissão falhou. Confira a saída do serviço admission-tests." }
} finally {
    docker compose -p $admissionProject -f $admissionCompose down --volumes --rmi local
}
```

Registre o commit e o resumo dos quatro testes. A rodada cobre abertura pelo portal, checklist
interno, cadastro e vínculo, envio e retorno, seleção e download exato do comprovante, conferência
e entrega, além da compatibilidade das migrações. A resposta externa é registrada de forma simulada.

Para a conferência visual, use um cliente fictício. Abra uma admissão pelo portal, confira os itens
no escritório, registre o vínculo, o envio e o retorno aceito. Indique um documento vinculado e
acompanhe a situação da versão no cartão até a entrega. Por fim, abra o portal e confira a versão
entregue. Registre o resultado para desktop e celular.

## Validação dos controles do portal com Docker Desktop

Na raiz do checkout que deseja validar, use o PowerShell com o Docker Desktop em modo de contêineres Linux.

```powershell
.\tests\validate-portal.ps1
```

A rodada testa os três perfis e a prévia, o histórico das configurações, a abertura e a consulta de solicitações, documentos e envios, conversas e chat da sala, além de reuniões e gravações compartilhadas. Os cenários executam migrações em um PostgreSQL descartável sem portas publicadas. A imagem de teste inclui os arquivos de exemplo versionados em `samples/business-files`, usados na compilação do projeto de integração. O projeto Compose é exclusivo de cada rodada e seus recursos são removidos ao final.

A aprovação exige que os cinco cenários tenham sido executados e aprovados no relatório TRX. Em **TestResults/portal-validation**, a pasta da rodada guarda o commit, a indicação de alterações locais em arquivos rastreados e o relatório emitido pelo teste, quando disponível. Se a construção ou a execução falhar antes de emitir o TRX, confira a saída do terminal.

A rodada cobre as rotas e permissões automatizadas. A experiência visual no portal e a chamada WebRTC entre dispositivos continuam sendo verificadas nos procedimentos correspondentes.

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


## Validação do Departamento Pessoal com Docker Desktop

Na raiz do checkout, com o Docker Desktop em modo de contêineres Linux, execute no PowerShell:

```powershell
.\tests\validate-portal.ps1 -Suite dp
```

A rodada usa um banco PostgreSQL temporário e registra o commit e o relatório TRX em
**TestResults/dp-validation**. A aprovação exige os sete testes de integração, que cobrem
admissão pelo portal e pela equipe, checklist, histórico, migração de solicitações,
acompanhamento externo, comprovante versionado e entrega fora do portal, registro e correção de
previsões de alteração de cargo, além de abertura, pendências, guia e fechamento da competência
da folha.
