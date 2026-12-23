# Validação local e GitHub Actions manual

Por decisão do responsável (#206), enviar commits e abrir PRs não dispara o workflow CI.
A execução padrão é local. Os testes continuam automatizados: os comandos os executam na
máquina de desenvolvimento, sem usar os servidores do GitHub Actions.

## Homologação do Fiscal, Departamento Pessoal e Contábil

No checkout da revisão em homologação, execute na raiz pelo PowerShell com o Docker Desktop em modo Linux.

```powershell
.\tests\validate-releases.ps1
```

A execução usa um projeto Compose exclusivo e um PostgreSQL 17 temporário sem portas expostas.
A execução padrão exige 22 resultados aprovados, com sete cenários de DP, três fiscais e doze contábeis.

Durante o desenvolvimento, use `-Modulo Contabil` para executar só os doze cenários contábeis. Também estão disponíveis `-Modulo Fiscal` e `-Modulo DP`. Para homologar a versão inteira, execute o comando sem o parâmetro ou use `-Modulo Todos`.

```powershell
.\tests\validate-releases.ps1 -Modulo Contabil
```

O commit, o módulo selecionado, o TRX quando gerado e a saída do Docker em `release-validation.log` ficam na pasta da rodada em `TestResults/release-validation`.

### Conferir um TRX salvo

Com Python 3.9 ou superior, substitua `<rodada>` pela pasta da execução. Use a revisão indicada em `source.txt` para comparar com os cenários daquela versão.

```powershell
python .\tests\release-validation.py --report ".\TestResults\release-validation\<rodada>\release-validation.trx" --module Contabil
```

Sem `--module`, a conferência exige todos os módulos, mesmo que haja um módulo definido no ambiente. Para rodadas parciais, informe `Fiscal`, `DP` ou `Contabil`. O comando apenas lê o arquivo e retorna erro se faltar um cenário, houver duplicidade, resultado inesperado ou falha. A conferência não comprova a origem do arquivo nem a limpeza do Docker.

Para conferir a v0.6 na interface, use um cliente e documentos fictícios em uma instalação de homologação:

1. Abra duas competências contábeis consecutivas e adicione as contas iniciais. Vincule uma versão de um comprovante contábil ou financeiro ao mês correspondente.
2. No primeiro mês, registre uma venda fictícia de R$ 100 com débito em Caixa e crédito em Receitas de vendas. No segundo, registre uma venda de R$ 60 e uma despesa administrativa de R$ 30 paga pelo Caixa. Registre uma venda adicional fictícia de R$ 20 e estorne esse lançamento no mesmo mês.
3. No diário do segundo mês, confira em Caixa o saldo de abertura de R$ 100 e o saldo ao fim da competência de R$ 130. Aplique filtros por data e histórico, confira os saldos após os lançamentos e compare a lista filtrada com o CSV.
4. No balancete do segundo mês, confira totais de R$ 130 em débitos e em créditos do mês. Baixe o CSV e compare com a tela. Em **Resultado do mês**, confira R$ 60 de receita, R$ 30 de despesa e resultado de R$ 30. Na comparação, o resultado cai de R$ 100 para R$ 30, uma variação de R$ -70. Exporte o resultado em CSV e confira as contas do mês, os totais comparativos e a variação de -70,00.
5. Em **Posição patrimonial**, confira R$ 130 no Caixa e R$ 130 no resultado acumulado, com diferença zero na conferência. Exporte o CSV e compare a linha de Caixa e os totais com a tela.
6. No segundo mês, escolha uma data posterior aos lançamentos anteriores e registre uma transferência de R$ 10 de Caixa para Bancos. Em **Movimentação de caixa**, selecione as duas contas. Confira abertura de R$ 100, entradas de R$ 80, saídas de R$ 50, transferências de R$ 10 e saldo final de R$ 130. A linha da transferência deve mostrar R$ 130 na coluna **Saldo após movimento**. Em **Exportar movimentação (CSV)**, confira as duas contas selecionadas, os mesmos totais e a linha de transferência com débito em Bancos e crédito em Caixa. Informe a data da transferência nos dois campos de data e consulte novamente. Confira R$ 130 de abertura e de saldo final, entradas e saídas zeradas e R$ 10 em transferências. O CSV deve trazer esse intervalo e apenas a transferência na seção de movimentos. Em **Conferir saldo final**, informe 135,00. Confira a diferença de R$ -5,00 na tela e no CSV da conferência. Repita com 130,00 e confirme que os saldos coincidem.
7. Conclua o checklist e registre a revisão. Confira que o mês revisado continua disponível para consulta.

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
