# Dependências entre competências fiscais

Primeira fatia de dependências da [#181](https://github.com/ViniciusSilva97/accounting-office/issues/181),
acompanhada na [#202](https://github.com/ViniciusSilva97/accounting-office/issues/202).
Decisão: [ADR0032](decisions/0032-fiscal-routine-release-dependencies.md).

## Usar

Na **Rotina fiscal** de uma competência já iniciada, abra **Dependências para liberação**.
Informe uma competência anterior já iniciada do mesmo cliente e a justificativa. Use
**Vincular competência anterior**. A lista distingue aguardando liberação, pré-requisito
liberado e vínculo cancelado. Cada página mostra até 50 vínculos, incluindo cancelamentos.
O contador de bloqueios considera todos os vínculos ativos, mesmo fora da página atual.

A conferência de documentos e a resolução de pendências continuam disponíveis. A liberação
final para processamento externo exige todas as competências anteriores vinculadas liberadas,
além das regras de pendências, evidências e revisor já existentes. O backend aplica o bloqueio,
inclusive com a página antiga aberta ou requisição direta. Um bloqueio exige conferir a rotina
anterior e tentar novamente; não conclui nenhuma etapa automaticamente.

Para dispensar um pré-requisito, use **Cancelar vínculo** com uma justificativa profissional.
Isso não conclui a competência anterior nem altera seu conteúdo. O vínculo cancelado permanece
consultável, com autor, motivo e horário UTC; a ação também aparece no histórico da competência.
Para exigir novamente a mesma competência, registre um novo vínculo com nova justificativa.
Repetir o mesmo envio não duplica cadastro/cancelamento nem reescreve a autoria original.

Somente membros ativos com acesso de alteração podem vincular/cancelar. Perfil Consulta lê,
mas não altera. Administração acessa o escritório; demais membros precisam da carteira vigente.
Portal externo, outros clientes e outros escritórios não recebem acesso aos vínculos.

## Limites e compatibilidade

- Pré-requisito deve ser estritamente anterior e pertencer ao mesmo cliente/escritório. Não há
  dependências da competência sobre si mesma, do futuro ou de outros serviços/clientes. A ordem
  temporal evita ciclos sem introduzir um editor de grafos.
- Até 20 vínculos ativos por competência; cancelamentos não consomem esse limite. Os motivos
  devem conter até 1000 caracteres. Uma mesma competência só pode ter um vínculo ativo.
- A rotina já liberada preserva suas dependências: não se cadastram/cancelam vínculos ativos
  depois disso. Repetição exata de um cadastro/cancelamento anterior é somente confirmação do
  resultado, sem alteração. O fluxo atual não reabre competências liberadas; se isso mudar,
  reabertura e invalidação das liberações dependentes exigem uma decisão própria.
- Nenhum vínculo é criado automaticamente, herdado na recorrência ou preenchido retroativamente.
  Rotinas antigas sem vínculos mantêm o comportamento. WorkflowVersion, TotalSteps, StepOrder,
  títulos, modelos, evidências, revisor e progresso permanecem preservados.
- O calendário de obrigações manuais é independente; esta fatia não vincula obrigações a etapas,
  calcula prazo legal ou implementa SLA. Esses comportamentos exigem PRs próprias.

## Teste dirigido com dados fictícios

1. Inicie duas competências consecutivas do mesmo cliente, sem liberar a primeira.
2. Na segunda, vincule a primeira com justificativa. Conclua as duas primeiras etapas:
   a liberação final deve recusar enquanto o pré-requisito estiver aberto.
3. Libere a competência anterior e repita a liberação atual: deve concluir, preservando o vínculo.
4. Em outra competência aberta, registre/cancele um vínculo com motivo. Confira o histórico;
   a dispensa não pode liberar a competência anterior.
5. Tente a própria competência, uma futura e uma não iniciada: devem ser recusadas. Consulte
   com perfil Consulta e depois retire a carteira; alteração e novos acessos devem ser negados.

Os testes automatizados exercitam a disputa cadastro/liberação, repetição, paginação/limite,
perda de permissão durante espera com identidade rastreada antiga, falha na auditoria com
rollback, migração e proteção de histórico. Isso não substitui a homologação manual do operador.

## Implementação e recuperação

IFiscalRoutineDependencyService é implementado pelo mesmo FiscalRoutineService scoped do
contrato existente. Cadastro toma trava de nonce própria e depois FiscalRoutineLock da competência
atual; cancelamento e liberação usam o mesmo FiscalRoutineLock. Não se toma a trava do pré-requisito:
a liberação anterior é terminal. Uma liberação anterior concorrente ainda não visível pode causar
recusa conservadora; basta consultar e repetir. Nenhuma etapa é avançada por inferência.

Autorização vigente é consultada sem tracking depois da espera, inclusive na liberação final.
A rotina-alvo também é recarregada sob a trava. Cadastro/cancelamento e auditoria são atômicos;
falha técnica exige uma nova requisição/contexto antes de repetir. O histórico genérico existente
registra IDs das dependências, competências e motivo. O registro próprio mantém identidade,
autoria, motivos e marcos; nenhuma exclusão física é oferecida. Proteções valem nos dois SaveChanges.

Migration aditiva `20261122000300_AddFiscalRoutineDependencies`: nova tabela, FKs compostas que
validam escritório/cliente/competências e atores, unicidade parcial de vínculo ativo e índice de
escopo da rotina. Sem backfill. Down após uso é recusado; preferir correção aditiva ou recuperação
controlada. SQL administrativo continua sujeito aos controles operacionais próprios.

Docker conserva comandos, serviços, opções e volumes. O backup PostgreSQL inclui os vínculos e
a auditoria. Não apague volumes para atualizar. SLA/indicadores e homologação da #181 seguem
pendentes; esta entrega não fecha v0.3 nem autoriza produção.
