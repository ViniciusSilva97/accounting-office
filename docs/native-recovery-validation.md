# Recuperação nativa para validação local

A política local de validação (#206/PR #207) permite verificar o comportamento sem consumir
GitHub Actions. O harness nativo executa o mesmo teste dirigido de recuperação usado pelo
harness Docker, com PostgreSQL e arquivos reais em ambiente descartável.

## O que é exercitado

- pg_dump/pg_restore completo em banco de destino diferente, sem resetar o destino restaurado;
- cópia dos arquivos de mídia e controles de lease/remoção, reprodução/range e download;
- concessões, revogação, isolamento, remoção pendente e retomada sob quota real;
- SLA em acompanhamento, cumprido, descumprido e cancelado, incluindo todos os campos e auditoria;
- consulta HTTP do SLA, bloqueio do portal, retomada do compromisso aberto e resultado terminal
  protegido contra edição nos SaveChanges síncrono e assíncrono.

A aplicação de origem é encerrada antes da cópia. O teste verifica conexão/identidade do banco
restaurado e compara os registros persistidos de origem/destino, inclusive precisão temporal.
O script exige um TRX com o cenário realmente aprovado; caso pulado não é sucesso.

## Preparar ambiente descartável

Use Linux ou WSL2, .NET 10, Bash, Python 3, tar, FFmpeg/ffprobe e PostgreSQL 17 com utilitários
pg_dump/pg_restore/psql/createdb/dropdb. Use um cluster exclusivo de testes, nunca a instalação
de operação. A suíte recria o banco fixo recording_restore_test.

Nesse cluster, prepare previamente a role de teste com permissão para criar seu próprio banco:

```sql
CREATE ROLE recording_restore_test LOGIN CREATEDB PASSWORD 'recording-restore-test-only';
```

Não são credenciais de produção. O runner não cria roles nem instala programas. Ele só aceita
loopback, a role/banco descartáveis fixos e uma porta numérica. O destino é criado com nome único
recording_restore_test_target_*. A limpeza remove o destino criado e os temporários; o banco
fixo de origem permanece como banco de testes e pode ser recriado pela próxima execução.

## Executar

Na raiz do checkout que deve ser validado, com as dependências de testes já disponíveis:

```bash
dotnet restore AccountingOffice.slnx
dotnet build AccountingOffice.slnx --configuration Release --no-restore
TEST_RECORDING_NATIVE_PG_PORT=55432 bash tests/recording-restore-native-smoke.sh
```

A porta deve corresponder ao cluster descartável já iniciado. O padrão do script é 5432.
Se os utilitários não estiverem no PATH, configure TEST_RECORDING_NATIVE_PG_BIN com seu diretório.
TEST_DOTNET_BIN permite indicar o executável dotnet. O driver gera um destino novo, mantém a
conexão em arquivo privado e o runner remove somente esse destino, após o teste.

Evidência: tests/AccountingOffice.IntegrationTests/TestResults/recording-restore-native.trx.
Registre também o commit, versão dos utilitários e resultado na PR. A execução comum da suíte
pode pular esse cenário por falta de harness; execute o comando dirigido para validá-lo.

## Limites e implantação

Este resultado comprova recuperação de PostgreSQL/arquivos e comportamento da aplicação por
TestServer, incluindo dados do SLA #204/PR #205. Não comprova construção da imagem, configuração
de containers, HTTPS/TURN ou homologação do servidor/aparelhos reais. A imagem Docker não foi
construída neste executor. Esses aceites operacionais continuam identificados separadamente;
não devem ser registrados como aprovados a partir do teste nativo.

Para o ambiente Docker, permanece o harness existente:

```bash
bash tests/recording-restore-smoke.sh accounting-office:validation
```

Ele executa as mesmas verificações de mídia e SLA após a recuperação pelos scripts operacionais
Docker. Nenhum comando de iniciar/atualizar o software ou opção de produção foi alterado.
