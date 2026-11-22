# Automação fiscal mensal

Entrega [#198](https://github.com/ViniciusSilva97/accounting-office/issues/198), dentro da
[#195](https://github.com/ViniciusSilva97/accounting-office/issues/195)/v0.3.
Decisão: [ADR 0030](decisions/0030-fiscal-monthly-automation.md).

## Autorizar uma empresa

1. Prepare a [recorrência assistida](fiscal-recurrence.md) com responsável e modelo.
2. Confira a [preparação administrativa](fiscal-automation-approval.md), com motivo e aprovação.
   Essa preparação não habilita execução por si só.
3. Na preparação, abra **Conferir autorização operacional mensal**.
4. Escolha dia (1 a 28), hora/minuto e limite de meses anteriores ao atual (0 a 2).
   Informe motivo e use **Conferir calendário e limites**.
5. Confira competência inicial, responsável, revisão exata/títulos, fuso e primeira geração.
   Marque o aceite operacional e use **Autorizar execução mensal**.

O dia/horário é interno de geração, nunca vencimento legal. O processador cria uma rotina
e atribui o responsável autorizado; não conclui conferência, apuração ou transmissão.
Rotinas existentes conservam origem, progresso, prazo, responsável e revisor.

O processador da instalação começa **desligado**, inclusive no perfil LAN. A tela distingue
autorização do cliente e habilitação global; salvar autorização com o processador desligado
não inicia trabalho. Não há herança automática de autorizações das versões anteriores.

## Habilitar no Docker para homologação

No `.env` habitual, após conferir as autorizações com dados fictícios:

```dotenv
FISCAL_AUTOMATION_ENABLED=true
```

No PowerShell, mantendo projeto e volumes habituais:

```powershell
git switch main
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
```

Para parar novas execuções globalmente, altere para `false` e recrie o web com o mesmo comando.
Não use `down -v`. Os comandos de atualização permanecem iguais; a nova opção é opt-in.
O desligamento/reinício pode interromper tentativa em curso; o lease persistido permite recuperação.
O processador não é uma aprovação de produção do restante da aplicação.

Configuração `FiscalAutomation`: Enabled=false, PollIntervalSeconds=60, BatchSize=20.
Intervalo permitido de 1 a 3600 segundos; lote de 1 a 100 políticas. O worker usa o mesmo
processo web, sem contêiner, cron ou dependência nova. Alterações exigem reinício/recriação.

## Calendário, recuperação e revisão

- Uma competência por política/ciclo. Próximo mês só avança junto do recibo e da rotina.
- Limite 0: somente o mês atual; 1: permite um mês anterior; 2: dois anteriores.
  A diferença é de meses de calendário, não de dias. Atraso maior exige revisão antes
  de qualquer geração: não há recuperação ilimitada após indisponibilidade.
- A geração ocorre a partir do dia/horário aprovado no mês da competência. Horário
  inexistente por DST é adiado até o primeiro minuto válido; horário repetido usa a
  primeira ocorrência UTC. O intervalo de consulta e indisponibilidade podem adiar a execução.
- Até três tentativas técnicas por mês. Depois de falhar, espera um minuto após a primeira
  e cinco após a segunda. A terceira exige revisão e nova autorização operacional.
- Cada tentativa tem lease de dois minutos. O worker limita seu processamento a um minuto.
  Cancelamento/reinício deixa a tentativa persistida; após expirar o lease, registra
  interrupção, aplica a espera e retoma sem duplicar. Interrupções também consomem tentativas.
- Configuração assistida alterada/pausada, preparação revogada/substituída, cliente/escritório
  indisponível, perda de habilitação do aprovador/autorizador/responsável, fuso alterado ou
  revisão não aprovada bloqueiam sem avançar. Revisões futuras são conferidas quando passam
  a valer; não são aprovadas implicitamente junto de uma família.
- A autorização operacional conserva a preparação e o primeiro mês aprovados. O avanço
  automático atualiza a versão esperada de sua política atomicamente; não transforma a
  preparação em uma aprovação humana de cada nova competência. Uma execução assistida
  concorrente invalida essa expectativa e exige revisão antes da próxima geração automática.

Use **Pausar automação** para parar somente o processo daquele cliente. A pausa conserva o
mês pendente e o histórico. Para retomar, confira uma preparação atual e faça nova prévia e
autorização operacional. Revogar a preparação também impede novas execuções; restauração de
acesso não retoma automaticamente uma política já bloqueada. Revisões/exaustão são tratadas
pelo administrador na tela; esta entrega não envia uma notificação externa de escalonamento.

## Conferir o resultado

A tela mostra habilitação global, estado por cliente, geração prevista, última tentativa,
última conclusão, tentativas do mês, próxima tentativa técnica e motivo do bloqueio. Isso
é diagnóstico persistido, não promessa de execução no minuto exato nem heartbeat do servidor.
Resultados são paginados em 20 por página. O histórico da rotina distingue **Sistema · automação
mensal**, autorizador humano e responsável. Recibos assistidos anteriores permanecem intactos.

Falha técnica reverte rotina, planejamento, recibo de sucesso e cursor juntos. A tentativa
já reservada permanece e recebe um resultado técnico em uma transação/escopo novos. Se o
banco estiver indisponível até para registrar a falha, o lease preservado permite retomar.
Resposta perdida após commit não sobrescreve sucesso nem volta o cursor.

## Teste dirigido

1. Autorize um cliente fictício com processador global desligado; confira que nada foi gerado.
2. Para observar execução no mesmo dia, escolha o mês atual e um dia/horário já passados,
   dentro dos limites apresentados. Habilite o processador e aguarde a consulta periódica.
3. Confira responsável, títulos/origem, recibo de sistema e próximo mês. Atualize/reenvie
   a tela: não deve criar outra rotina ou avançar novamente.
4. Repita com competência já aberta e progresso/prazo: os dados devem permanecer iguais.
5. Pause a automação e confira preservação. Faça nova prévia/autorização para retomar.
6. Retire acesso do responsável, revogue a preparação ou publique revisão que passe a
   vigorar no próximo mês. Quando a tentativa for elegível, deve exigir revisão sem avanço.
7. Consulte como analista/portal ou outra empresa: administração é negada; carteira continua
   controlando as rotinas geradas. Não altere relógio/banco reais para simular falhas ou DST.

Concorrência entre processadores e abertura manual, fuso/DST, backlog, falha induzida antes
do commit, resposta perdida depois do commit, cancelamento e lease são exercitados no CI.
Homologação no ambiente do responsável permanece na #195; não conclui a v0.3.

## Persistência e operação

Migration `20261122000100_AddFiscalAutomation`: autorizações imutáveis, política por
recorrência, tentativas e resultados de sistema. FKs compostas preservam escopo; índice único
por tentativa e por política/versão bem-sucedida impedem recibos concorrentes. SaveChanges
síncrono/assíncrono protege autorizações, tentativas, resultados e exclusão de políticas.

Travas: recorrência por cliente antes de FiscalRoutineLock por competência e conteúdo.
Claim, execução e registro de falha usam escopos/transações separados; cada um recarrega o
estado sob a trava. Pausa/reautorização e execução respeitam a mesma serialização. Não existe
chamada ao fluxo assistido com ID humano para produzir autoria de sistema.

O cursor compartilhado mantém Mode=Assisted. UpdatedById conserva o último autor humano;
LastChangeWasAutomatic identifica alteração pelo sistema, com recibo tipado separado. A
interface não atribui o avanço ao humano. Isso não torna o modo assistido uma autorização.

Backup PostgreSQL inclui todos esses registros; restaure banco e demais volumes pelo
procedimento operacional existente. Mantenha o processador global desligado durante a
recuperação e confira autorizações, competências e limites antes de habilitá-lo novamente. Down após qualquer autorização é recusado. Use correção
aditiva ou recuperação controlada de cópia, preservando autorizações e auditoria. O processador
fiscal aceita concorrência com exclusão PostgreSQL; isso não libera múltiplas instâncias do
aplicativo com vídeo, que mantém limites próprios de presença em memória.
