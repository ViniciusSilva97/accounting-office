# Preparação da autorização automática fiscal

Primeira fatia da [#195](https://github.com/ViniciusSilva97/accounting-office/issues/195),
acompanhada na [#196](https://github.com/ViniciusSilva97/accounting-office/issues/196).
Decisão: [ADR 0029](decisions/0029-fiscal-automation-approval-preparation.md).

## Disponibilidade e limite

Administradores podem registrar uma revisão explícita da configuração para preparar a
automação. **A preparação não habilita o processador.** Aprovar nesta tela não agenda
tarefas, não cria competências e não altera o modo Assisted. Para executar, confira a [autorização operacional mensal](fiscal-monthly-automation.md),
com calendário, limites e habilitação global separados.

Esta preparação não é autorização operacional. A #198 implementa o processador com
agendamento, limites, recuperação de meses atrasados e identidade próprios, todos
apresentados para autorização separada. Nenhuma política
preparada poderá ser convertida silenciosamente em execução automática.

## Preparar e revogar

1. Como administrador, abra **Rotina fiscal → Recorrência mensal assistida**.
2. Configure/ative a recorrência assistida, conferindo responsável e modelo. Essa ativação
   continua permitindo somente confirmação humana mensal.
3. Abra **Preparação da autorização automática**, informe o motivo e use **Conferir prévia
   da autorização**. A prévia não grava.
4. Confira cliente, versão, competência inicial, responsável, revisão/títulos e fuso.
   Marque a confirmação que explica que a preparação não ativa execução e use **Registrar
   aprovação preparada**.
5. Confira o histórico com autoria e motivo. Para desistir, informe um motivo em
   **Revogar aprovação preparada**. A revogação também funciona depois de pausar ou
   alterar a configuração assistida e conserva a referência ao que foi aprovado.

O estado compara a última decisão com a configuração e a elegibilidade atuais. Alterar
configuração, avançar manualmente a competência, mudar revisão aplicável ou fuso exige
nova conferência. Cliente/responsável/aprovador indisponíveis impedem a preparação e
são informados na consulta. Esse diagnóstico não promete uma invalidação permanente
em segundo plano neste serviço de preparação. O processador operacional revalida
separadamente sua autorização a cada tentativa.

O histórico conserva até 20 decisões por página, ordenadas pela sequência, mesmo com
horários iguais. Revogar ou preparar novamente acrescenta uma decisão; não edita a
anterior. A autoria é a do administrador real. Não há evento fingindo execução do sistema.

## Teste dirigido com dados fictícios

- Confira a prévia e volte: não deve aparecer decisão no histórico.
- Confirme sem marcar o aceite ou sem motivo: não deve gravar. Confirme corretamente:
  aparece uma aprovação e nenhuma rotina/recibo de execução é criada.
- Abra duas abas antes de confirmar. Confirme em uma e depois na outra: a segunda
  informa alteração e não acrescenta decisão com a versão antiga.
- Altere o modelo após abrir a prévia ou altere o fuso: a confirmação antiga é recusada.
- Execute um mês pelo fluxo assistido: a aprovação preparada anterior exige revisão;
  seus dados históricos permanecem iguais.
- Pause a recorrência e revogue a aprovação: registra revogação do snapshot original,
  sem apagar configuração, competências ou recibos.
- Retire acesso do responsável ou habilitação administrativa do aprovador: a consulta
  informa o impedimento. Analista, portal e outro escritório não gerenciam a preparação.

## Persistência e concorrência

Migration aditiva `20261121000100_AddFiscalAutomationApprovals`: tabela de decisões
com sequência única por recorrência, referências compostas a configuração, decisão
anterior, atores e revisões. Não cria aprovações para configurações antigas. Down é
recusado após qualquer decisão para preservar aprovação e revogação.

`IFiscalAutomationApprovalService` é o contrato Application; o serviço EF revalida
administração/carteira/cliente/responsável e versão. Aprovação toma a mesma trava de
recorrência por cliente, depois FiscalRoutineLock e conteúdo na validação do modelo.
Revogação toma somente a trava de recorrência. Não há nova ordem inversa de locks.
Decisão e AuditEvent humano são persistidos na mesma transação; falha técnica reverte
ambos e exige nova requisição/contexto para repetir. SaveChanges síncrono/assíncrono
impedem alterar/excluir decisões. SQL administrativo continua sujeito a controles próprios.

A preparação mantém os comandos e os volumes habituais; a opção global para execução
está no guia operacional. O backup PostgreSQL inclui as novas
decisões. Para reverter depois de uso, prefira correção aditiva ou recuperação controlada
de uma cópia; não apague histórico ou volumes. Homologação manual e automação operacional
continuam na #195/#181; esta entrega não conclui a v0.3 ou libera produção.
