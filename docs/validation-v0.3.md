# Homologação dirigida da v0.3

Roteiro e registro de homologação da #181.
Use empresas/contatos fictícios em ambiente de homologação e anote o commit efetivamente instalado.

## Preparação

Atualize a main no ambiente de homologação com o procedimento Docker habitual. Confira acesso
pelos perfis de administrador, membro atribuído e Consulta, e o fuso do escritório. Registre o
resultado da construção da imagem e da execução em Docker.

## Cenários

| Cenário | Ação e resultado esperado |
| --- | --- |
| Catálogo versionado | Publique uma revisão e confira prévia/vigência. Outra revisão não altera títulos ou origem de competências existentes. |
| Seleção de modelo | Inicie nova competência com seleção explícita e confira origem/revisão. Repetir a confirmação não duplica nem modifica a competência criada. |
| Recorrência assistida | Configure, confira prévia e confirme um mês. Repita: sem duplicação. Pause: geração recusada; retome e confira cursor e recibos. |
| Calendário de obrigações | Cadastre competência de um mês com vencimento no seguinte. O calendário filtra pelo vencimento. Altere com motivo, conclua, reabra e cancele; confira histórico. |
| Dependências | Na competência atual, vincule uma anterior aberta. A liberação final é recusada até liberar a anterior ou cancelar o vínculo com motivo. |
| SLA em prazo | Informe prazo alguns minutos adiante, complete as etapas e libere antes dele. Confira Cumprido, instante, autor e histórico. |
| SLA vencido | Em outra competência, informe prazo anterior ao momento atual e libere. Confira Descumprido. Não altere o relógio do computador para testar. |
| Revisão do SLA | Antes de liberar, altere, cancele e reative com motivos. Outra aba com versão antiga não sobrescreve. Depois de liberar, resultado/prazo ficam preservados. |
| Indicadores | Confira iniciadas/concluídas/abertas e prazos com a carteira. Abertas sem prazo ou responsável não somem. Totais gerais não mudam só por trocar a página. |
| SLA agregado | No painel de indicadores, confira pendentes, cumpridos, descumpridos e cancelados. A taxa usa somente cumpridos + descumpridos; rotina antiga sem SLA permanece fora da base. |
| Carteira/perfis | Consulta lê sem alterar; membro vê somente sua carteira. Revogue a atribuição e confira novos acessos. Outra empresa/escritório e portal não ganham acesso interno. |
| Preservação | Competências anteriores mantêm três etapas, títulos, origem, progresso, evidências, revisores e justificativas. |

O limite inclusivo exato, concorrência, empate/retrocesso de relógio e fuso são cobertos por testes
automatizados. O operador não precisa manipular horário do servidor ou enviar requisições artificiais.

## Fechamento integrado (#212)

1. Use um cliente fictício e abra duas competências consecutivas. Na mais recente, escolha uma revisão de modelo e anote seus títulos. Publique uma revisão com vigência posterior e confira a origem e os títulos da competência aberta.
2. Atribua um responsável e outro colaborador como revisor. Vincule a competência anterior, registre uma evidência com a versão do documento, informe um SLA futuro e abra uma pendência.
3. Conclua a conferência de documentos. Com a pendência aberta, tente avançar a segunda etapa. Resolva a pendência e conclua essa etapa. Com a competência anterior aberta, tente a liberação pelo revisor. Em cada recusa, confira o progresso, o histórico e a ausência de resultado de SLA.
4. Libere a competência anterior. Tente liberar a atual como responsável e depois como revisor. Somente o revisor deve conseguir. Confira um único resultado, autor e instante no histórico, a versão da evidência e os totais da competência no painel.
5. Registre commit, perfis, competência, resultado observado e eventual divergência. A falha induzida de auditoria e a concorrência são exercitadas pelo teste automatizado em banco descartável.

## Automação e recuperação

A #195 mantém a homologação assistida/automática própria. O processador mensal continua false
por padrão; este roteiro não exige ligá-lo. Se for validar o modo automático, use o procedimento
[fiscal-monthly-automation.md](fiscal-monthly-automation.md) e registre autorização/configuração,
tentativas, resultados e recuperação no ambiente escolhido. Não ativar por inferência.

A recuperação dirigida de PostgreSQL/arquivos e SLA pode ser reproduzida pelo
[harness nativo](native-recovery-validation.md). O [harness Docker](recording-restore-validation.md)
e os procedimentos de cópia/restore da instalação permanecem como evidências operacionais próprias.
Vídeo, reuniões longas/aparelhos e rede real mantêm suas issues específicas.

## Registro da homologação em 03/12/2026

| Evidência | Resultado |
| --- | --- |
| Commit da aplicação | `a4e0cee90ed8a0c81cbea3bf2df8819407ae2de1` |
| Ambiente | Windows com Docker Desktop e HTTPS na rede local. |
| Carteira Fiscal | O responsável confirmou o cenário dirigido de bloqueios por pendência e dependência, liberação pelo revisor e conferência do SLA no histórico. |
| Recorrência | Aceite geral informado pelo responsável para a etapa assistida e automática, com resultados por cenário sem registro. [#195](https://github.com/ViniciusSilva97/accounting-office/issues/195) |
| Docker e restauração | A imagem Release compilou e os serviços subiram. O teste isolado restaurou PostgreSQL e volumes com dados fictícios e rejeitou pacote corrompido e destino ocupado. [#204](https://github.com/ViniciusSilva97/accounting-office/issues/204) |
| Regressão automatizada anterior | Execução da #212 sobre a base da PR #211 com 574 testes aprovados, 88,4% de cobertura, build Release e guard async. |

A [#181](https://github.com/ViniciusSilva97/accounting-office/issues/181) consolida o aceite interno da v0.3. O fuso do ambiente e os resultados manuais por etapa ficaram sem registro. O aceite de produção segue os critérios do [roteiro v1.0](roadmap-v1.md).
