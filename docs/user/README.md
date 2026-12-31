# Guia do usuário

## Conferir a movimentação de caixa

Abra **Movimentação de caixa** na competência e selecione as contas de caixa e banco que deseja acompanhar. A consulta mostra o saldo de abertura, as entradas, as saídas e o saldo final das contas escolhidas. Para conferir parte do mês, preencha a data inicial, a data final ou ambas e clique em **Consultar movimentação**. O saldo de abertura considera os lançamentos anteriores à data inicial, inclusive os da mesma competência. Um débito e um crédito entre duas contas selecionadas aparecem como transferência interna e têm efeito zero no saldo conjunto. A tabela exibe os movimentos do mais antigo ao mais recente e mostra o saldo das contas selecionadas após cada linha. Use o histórico de cada movimento para abrir o lançamento no diário. Clique em **Exportar movimentação (CSV)** para baixar o resumo e os movimentos das contas no intervalo consultado, com o débito, o crédito e o saldo após cada movimento. Ao importar em uma planilha, escolha UTF-8 e ponto e vírgula e trate os códigos como texto.

Em **Conferir saldo final**, informe o saldo que consta no extrato ou na contagem da data final. Se você consultou várias contas, informe a soma dos saldos conferidos. Clique em **Comparar saldo** para ver a diferença calculada como saldo contábil menos saldo informado. Use **Exportar conferência (CSV)** para guardar o resultado da comparação junto com os movimentos.

## Consultar a posição patrimonial

Na competência contábil ou no balancete, clique em **Posição patrimonial**. A consulta usa os saldos registrados até o fim do mês e mostra as contas com saldo de ativo, passivo e patrimônio líquido. O resultado que permanece nas contas de receitas, custos e despesas é somado na conferência do patrimônio líquido. Use o código da conta para abrir o diário e confira a diferença entre o total do ativo e o total do passivo e patrimônio líquido com resultado. Use **Exportar posição (CSV)** para baixar as contas e os totais da tela. Ao importar em uma planilha, escolha UTF-8 e ponto e vírgula e trate o código como texto para preservar zeros à esquerda.

## Consultar a DRE por exercício

Em **Resultado do mês**, clique em **DRE por exercício**. A consulta reúne janeiro a dezembro e soma os movimentos de resultado conforme as rubricas ou categorias salvas de cada competência. Não soma os saldos de abertura. A tabela de conferência indica o modelo, a situação, a revisão da classificação e o resultado mensal. Clique no mês para tratar suas pendências.

A tabela anual só aparece quando os doze meses estão abertos, o mesmo modelo vale em todos eles e as contas com movimento de resultado estão classificadas. Meses abertos sem movimento de resultado contribuem com zero. Uma classificação ausente ou incompleta bloqueia a consolidação. A comparação com o ano anterior exige que ele também esteja completo e use o mesmo modelo. Preserve o enquadramento correto de cada mês mesmo quando isso impedir a consolidação automática.

Esta é uma prévia interna com os dados disponíveis a cada consulta. Ela não congela os lançamentos, não distingue lançamentos de encerramento e não realiza a apuração ou transferência do resultado. Consulte-a antes dos lançamentos de encerramento para conferência. Exercícios parciais, transições de modelo, assinatura e impressão anual serão tratados em etapas posteriores.

## Consultar o resultado do mês

### Configurar o modelo contábil

Em uma competência aberta, acesse **Resultado do mês → Modelo contábil → Configurar vigência e consultar histórico**. Escolha NBC TG 1002, NBC TG 1001, NBC TG 1000 ou Normas completas. Confira o período exibido e clique em **Salvar modelo**. A escolha é manual e independe do cadastro tributário. Sem configuração, a tela informa que ainda não há modelo definido.

A vigência começa no mês exibido e vai até o mês anterior à próxima alteração cadastrada. A versão mais recente prevalece quando há correções com o mesmo início. O histórico mantém as versões anteriores. Repetir o modelo vigente não cria versão. Uma competência revisada no intervalo bloqueia a mudança. Se outro usuário alterar o histórico, recarregue a página antes de tentar novamente.

A configuração identifica o modelo e determina qual prévia de DRE estará disponível na competência. O simulador CPC 51 permanece disponível, com avisos sobre o enquadramento e eventuais diferenças entre os meses comparados.

### Imprimir a prévia mensal da DRE (NBC TG 1000, 1001 e 1002)

Com o modelo e as rubricas do mês salvos, clique em **Imprimir prévia da DRE / PDF**. A página A4 inclui a identificação do cliente, a competência, os totais do modelo e a composição por conta. A coluna comparativa usa apenas o mês anterior com o mesmo modelo e rubricas completas salvas. As versões das classificações aparecem no relatório. Se o modelo, a versão ou as contas mudarem, recarregue a competência e confira as rubricas. Use Ctrl + P para salvar o PDF pelo navegador. A prévia é uma consulta sem assinatura ou congelamento dos saldos; a emissão anual permanece em desenvolvimento.

### Conferir a DRE de pequenas e médias empresas

Em **Resultado do mês**, confira se o modelo vigente é **NBC TG 1000**. Abra **Rubricas por conta**, classifique todas as contas com movimento e clique em **Salvar rubricas da DRE**. A prévia mensal usa a estrutura da seção 5.7 da NBC TG 1000 (R1).

Use **Despesas gerais** quando aplicável. Em **IRPJ e CSLL sobre o lucro**, inclua somente os tributos das operações continuadas. Para uma operação descontinuada, atribua à mesma rubrica os lançamentos do resultado e dos tributos correspondentes. Se o valor já estiver líquido, evite descontar os tributos novamente. Se uma conta misturar naturezas, revise a escrituração antes de classificar. O sistema não calcula o imposto nem determina se uma operação é descontinuada.

Exemplo de conferência: R$ 80 de resultado líquido das operações continuadas e R$ 15 líquidos de operações descontinuadas totalizam R$ 95 de lucro. O mês anterior só aparece na prévia se tiver o mesmo modelo e classificação completa. A emissão anual e a demonstração do resultado abrangente ficam fora desta prévia.

### Conferir a DRE da pequena empresa

Para **NBC TG 1001**, abra **Resultado do mês → DRE mensal · Pequenas empresas**. Em **Rubricas por conta**, classifique todas as contas movimentadas e selecione **Salvar rubricas da DRE**. A prévia segue a estrutura do Anexo III da ITG 1000. Ela destaca o resultado antes dos tributos sobre o lucro, o efeito de IRPJ e CSLL e o lucro ou prejuízo líquido. Vincule a despesa contabilizada à rubrica correspondente. O sistema não calcula os tributos nem presume o regime tributário.

A comparação exige a mesma norma e rubricas completas nas duas competências. O histórico fica separado por modelo, cliente e mês. Ao corrigir o enquadramento, confira as rubricas do modelo escolhido. A gravação não substitui a revisão nem a emissão anual. O CSV mantém o resultado por conta.

### Conferir a DRE da microentidade

Quando o modelo vigente é **NBC TG 1002**, a competência com movimento de resultado mostra a prévia mensal baseada no Anexo IX da ITG 1000. Em **Rubricas por conta**, escolha uma rubrica para cada conta com movimento, inclusive contas inativas e movimentos estornados. Confira os lançamentos pelos links do quadro por conta. Se uma conta reunir naturezas distintas, revise o plano e os lançamentos antes de classificá-la.

Clique em **Salvar rubricas da microentidade** antes de revisar a competência. A gravação é por cliente e mês, independente do simulador CPC 51. Uma seleção incompleta impede o cálculo. Os valores já têm o sinal do lançamento, inclusive nas deduções e nos estornos. Os subtotais servem para conferência e não devem ser somados novamente. A comparação só aparece quando o mês anterior também usa NBC TG 1002 e tem rubricas completas salvas.

Esta prévia não substitui a demonstração anual assinada. O CSV continua exportando o resultado mensal por conta.

### Conferir o resultado

Em **Conferir composição por conta**, verifique a categoria e o efeito de cada conta no resultado atual. Selecione o código para consultar os lançamentos no diário.

Para clientes em **Normas completas**, salve todas as categorias e clique em **Imprimir prévia CPC 51 / PDF**. Na nova aba, use Ctrl + P e escolha **Salvar como PDF**. A impressão consulta os movimentos atuais com a classificação salva. Uma simulação temporária não libera a impressão. Se a versão mudou ou surgiram contas sem categoria, recarregue a tela e confira a classificação. A coluna anterior só aparece com movimentos e classificação completa gravada em Normas completas. O documento é uma prévia mensal interna, sem assinatura e sem congelamento de saldos.

Em **Simular DRE por categoria · CPC 51**, selecione uma categoria por conta e clique em **Calcular simulação**. Para gravar, use **Salvar classificação do mês**. A gravação exige todas as contas do mês atual e guarda versão, responsável e data por cliente e competência. Repetir a mesma classificação não gera nova versão. Recarregue a tela se outro usuário tiver salvo antes. A revisão da competência bloqueia alterações. A comparação usa a versão do mês anterior quando disponível. Caso contrário, ela simula o mês anterior com a seleção atual, sem gravar nada nele. As versões registram classificações, não congelam os saldos dos lançamentos. Cada coluna permanece pendente até classificar todas as contas com movimento naquele mês, inclusive as estornadas. Revise o enquadramento e a atividade principal antes de interpretar os subtotais. Use apenas para conferência interna em empresas sem investimento ou financiamento como atividade principal. O cálculo pressupõe uma categoria por conta e operações descontinuadas já líquidas dos respectivos tributos. A simulação não altera o plano, o CSV ou o histórico e não emite uma demonstração formal.

A **Prévia da DRE** separa vendas, serviços, custo das mercadorias vendidas e despesas administrativas quando grupo, código e nome coincidem com o plano inicial. Custos e despesas aparecem com o sinal do efeito no resultado. Contas diferentes ficam listadas com acesso ao diário. Nesse caso, o resultado bruto fica pendente e o resultado do mês continua incluindo todas as contas de resultado. A prévia serve para conferência interna. O CSV mantém o formato do resultado mensal.

Na competência contábil, clique em **Resultado do mês**. A tela reúne os movimentos das contas de receitas, custos e despesas do mês. O total resulta das receitas menos os custos e despesas, com os estornos refletidos nas contas correspondentes. Selecione uma conta para conferir os lançamentos no diário. Quando o mês anterior estiver aberto, a tela também mostra as receitas, os custos e despesas e o resultado dos dois meses, com a variação em reais. Clique no mês anterior para abrir seu resultado. Use **Exportar resultado (CSV)** para baixar as contas do mês e os totais comparativos. Escolha UTF-8 e ponto e vírgula ao importar em uma planilha. A comparação deixa em branco os valores do mês anterior quando ele ainda precisa ser aberto.

## Consultar o balancete de conferência

Na ficha do cliente, abra **Competências contábeis**, consulte o mês e clique em **Balancete de conferência**. A tabela mostra o saldo anterior, os débitos e créditos do mês e o saldo final de cada conta, calculados com os lançamentos registrados no diário. O rodapé permite comparar os totais devedores e credores. Selecione o código de uma conta para conferir os lançamentos que compõem os movimentos do mês. Use **Exportar balancete (CSV)** para baixar as mesmas contas e totais. Ao importar o arquivo, escolha UTF-8, ponto e vírgula e trate o código da conta como texto para preservar zeros à esquerda.

## Registrar um lançamento contábil

Na ficha do cliente, abra uma **Competência contábil** e entre em **Lançamentos contábeis**. Escolha a data do movimento, preencha o histórico, selecione duas contas ativas e informe um único valor aplicado ao débito e ao crédito. Para relacionar um comprovante, vincule a versão do documento na competência e selecione o comprovante no lançamento. Após registrar a revisão, o mês fica disponível para consulta.

Em **Movimentação por conta**, confira os débitos, os créditos e a diferença do mês. O movimento líquido é devedor quando os débitos superam os créditos e credor quando os créditos superam os débitos. Selecione uma conta para consultar os lançamentos em que ela aparece. O total da competência permanece visível durante a consulta.

### Conferir o saldo acumulado por conta

Selecione uma **Conta** em **Lançamentos registrados**. O saldo de abertura é a diferença acumulada entre débitos e créditos das competências anteriores. Cada registro mostra o saldo após o lançamento, e o quadro mostra o saldo ao fim da competência. Os filtros de data e histórico mudam a lista exibida. Os saldos continuam considerando os lançamentos registrados para toda a conta até cada data.

### Exportar lançamentos para planilha

Em **Lançamentos registrados**, use **Filtrar lançamentos** para consultar um intervalo dentro da competência ou localizar um trecho em **Buscar no histórico**. A busca encontra termos como `inicio` e `início` independentemente de acentos e maiúsculas. As datas são opcionais e inclusivas. O filtro também funciona junto com a seleção de uma conta. Use **Exportar lançamentos (CSV)** para baixar os registros exibidos na lista. O quadro de movimentação mantém os totais da competência. O arquivo inclui os dois lados de cada lançamento, o valor, a referência da versão do comprovante e o identificador do lançamento original quando houver estorno. Ao importar em uma planilha, escolha UTF-8 e ponto e vírgula como separador. Importe as colunas de código de conta como texto para manter os zeros à esquerda.

### Estornar um lançamento

Em uma competência aberta, escolha **Estornar lançamento** no registro a corrigir, informe a data e o motivo e selecione **Registrar estorno**. A data deve ser igual ou posterior à original, dentro do mesmo mês. O sistema registra um lançamento pelo mesmo valor, com débito e crédito invertidos, e mantém o vínculo com o original. Use **Ver estorno** para localizar a correção.

## Organizar o plano de contas

Na ficha do cliente, abra **Plano de contas**. Use **Adicionar contas iniciais** para incluir o conjunto básico ou cadastre uma conta com código, nome e grupo. Os códigos existentes permanecem com os dados cadastrados para o cliente. Use **Inativar** para conservar uma conta no plano e **Ativar** para voltar a disponibilizá-la.

## Revisar uma competência contábil

Em **Comprovantes da revisão**, escolha a versão do extrato ou comprovante e clique em **Vincular comprovante**. Use **Baixar versão** para consultar o arquivo que foi conferido. Antes de registrar a revisão, você pode desvincular um comprovante e escolher outro. A tela preserva a versão e o histórico de quem vinculou ou desvinculou.

Na ficha do cliente, abra **Competências contábeis** e escolha o mês. Em **Documentos**, classifique os extratos e comprovantes como Contábil ou Financeiro e selecione a competência para que apareçam na lista. Use **Abrir competência**, conclua os itens do checklist e registre ou resolva as pendências. Quando o checklist estiver completo, use **Registrar revisão**. A tela mantém o checklist, as pendências e o nome de quem revisou.

## Navegação do Empreende Conecta

No escritório, o menu lateral dá acesso a **Painel**, **Clientes**, **Carteira fiscal**, **Agenda e reuniões** e **Resumo do escritório**. A busca do escritório fica no topo. No celular, use **Menu** para abrir a navegação.

No portal do cliente, **Conversas** reúne os atendimentos e indica as mensagens pendentes de leitura. Selecione um atendimento para consultar o histórico, responder ou solicitar um horário. No celular, o atalho **Conversas** fica visível ao lado dos avisos.

Em **Agenda e reuniões**, a recepção mostra os atendimentos que já podem ser acompanhados. Na lista de horários, escolha **Todos**, **Hoje** ou **Próximos 7 dias**. Ao voltar da sala da equipe, o sistema mantém o período escolhido.

Na **Sala de atendimento**, use os controles abaixo da área de vídeo. O chat e os documentos ficam ao lado no desktop. Em telas pequenas, **Ir para a conversa** leva ao chat abaixo do vídeo.

## Registrar desligamento

Em **Clientes → Departamento pessoal**, abra **Registrar desligamento** no vínculo com retorno aceito. Após processar o desligamento na folha, registre o último dia do vínculo e a referência, se houver. Confira os afastamentos em aberto e os eventos que avançam além da data. O vínculo mostra o desligamento no histórico.

## Registrar afastamentos

Em **Clientes → Departamento pessoal**, abra **Afastamentos** no vínculo com retorno aceito. Use **Registrar início** para abrir o período. Quando fechar o período, informe o **Último dia do afastamento** e use **Registrar encerramento**. A tela mantém os períodos anteriores para consulta e recebe apenas as datas do afastamento.

## Planejar férias

Em **Clientes → Departamento pessoal → Agenda de férias**, escolha o mês para consultar os períodos planejados e confirmados. Um período que atravessa meses aparece em cada mês que ele abrange. Use **Abrir vínculo** para consultar o histórico e os cancelamentos.

Em **Clientes → Departamento pessoal**, abra **Férias** no vínculo com retorno aceito. Informe o primeiro e o último dia do período e use **Planejar férias**. Para corrigir um período, use **Cancelar período**, informe o motivo e registre as novas datas. O período cancelado fica no histórico.

Após confirmar o período no sistema de folha, use **Registrar confirmação na folha** no período correspondente. Informe a referência, se houver. O histórico mostra a confirmação com a data do registro. Para ajustar um período já confirmado, siga o procedimento de correção no sistema de folha.

## Acompanhar competências da folha

Em **Clientes → Departamento pessoal**, abra **Competências da folha** e escolha o mês e o ano. Depois que a folha for processada no sistema externo, use **Registrar processamento** e informe a referência, se houver. A competência mostra a situação, quem abriu e quem registrou o processamento.

Em **Pendências da competência**, descreva o que falta e escolha **Marcar como resolvida** quando concluir. O cartão mostra quantas pendências estão em aberto e mantém as resolvidas com autoria e horário.

Em **Recibos e guias**, selecione o tipo e a versão do documento. O seletor mostra os arquivos classificados como **Departamento pessoal** para o cliente e o mês. Use o link para baixar a versão vinculada. **Desvincular** encerra a associação e mantém o arquivo em Documentos e o histórico da competência.

Em **Acompanhar fechamento**, clique no mês para ir ao cartão da competência. O resumo indica se falta registrar o processamento externo, quantas pendências estão em aberto e quais meses aparecem como **Pronta para fechar**. As competências fechadas continuam nos cartões abaixo.

Depois de registrar o processamento e resolver as pendências, confira os arquivos da competência e use **Fechar competência**. O cartão passa a mostrar a data e o responsável pelo fechamento. Os recibos, as guias e as pendências resolvidas continuam disponíveis para consulta.

## Atender uma solicitação fiscal pelo escritório

Na ficha do cliente ou em **Solicitações**, use **Nova solicitação fiscal**. Informe o assunto, descreva o que precisa ser analisado e selecione o canal pelo qual o cliente fez o pedido. O cartão registra quem abriu a solicitação. Use os vínculos de documentos do cartão para reunir os arquivos da conferência.

Quando precisar de aprovação, use **Solicitar aprovação**. Se a decisão chegar fora do portal, registre o resultado, o nome de quem o comunicou, a data, o canal e a referência do comprovante, se houver. O fluxo está disponível para clientes atendidos pelo escritório mesmo quando a ficha não tem contato cadastrado.

## Solicitar admissão pelo portal

Em **Equipe → Configuração do portal → Perfis do portal**, a tela indica o perfil atual ou **Personalizado**. Selecione **Atendimento online**, **Consulta de documentos** ou **Operação interna**, clique em **Ver prévia** e confira as opções antes de clicar em **Aplicar perfil**. Se outro administrador alterar as opções durante a revisão, gere uma nova prévia. O perfil ajusta as seis opções da página. Na consulta de documentos, os clientes acessam e baixam os arquivos liberados. Na operação interna, os módulos configuráveis ficam restritos à equipe e o cliente continua podendo acessar a própria conta. Você pode personalizar as opções depois.

Em **Equipe → Configuração do portal**, use **Acesso dos clientes à área de solicitações** para definir se os clientes podem acompanhar pedidos. Ao desativar, a equipe continua operando e consultando o histórico. Ao reativar, os clientes recuperam o acesso aos pedidos conforme suas permissões, e a opção de abertura de novas solicitações volta a valer.

Em **Equipe → Configuração do portal**, use **Reuniões para clientes** para controlar a agenda, a entrada em salas, as chamadas e o acesso às gravações pelo portal. Os atendimentos, convites e permissões de gravação ficam registrados e voltam a valer na reativação conforme suas regras. A equipe mantém a agenda e os registros conforme suas permissões.

Em **Equipe → Configuração do portal**, use **Conversas e chat para clientes** para pausar ou reativar as conversas do portal e o chat nas reuniões. A equipe autorizada pode consultar o histórico durante a pausa. Os clientes continuam usando agenda, chamadas e documentos disponíveis conforme as demais configurações.

Em **Equipe → Configuração do portal**, desative **Acesso dos clientes à área de documentos** para restringir os arquivos ao escritório. Enquanto a área estiver desativada, o portal bloqueia consulta, downloads e novos envios. Solicitações e conversas continuam disponíveis conforme as permissões, com os documentos do acervo ocultos. Reativar a área restaura o acesso aos arquivos autorizados e volta a aplicar a configuração independente de envio.

Em **Equipe → Configuração do portal**, a opção **Envio de novos arquivos pelos clientes** controla o envio individual e em lote em Documentos e o envio de novos anexos em Solicitações. A consulta, o download e o vínculo de arquivos existentes continuam seguindo as permissões do cliente.

Em **Equipe → Configuração do portal**, a administração pode desativar ou reativar a abertura de novas solicitações pelos clientes. Ao desativar, os clientes continuam acompanhando seus pedidos existentes e acessando os documentos liberados. Para abrir uma admissão pela equipe, use **Nova admissão** na ficha do cliente.

Quando o cliente passa os dados ao escritório, abra a ficha da empresa em **Clientes** e escolha **Nova admissão**. Informe nome, cargo, data prevista de início e canal de recebimento. O pedido abre na lista de **Admissões**, onde a equipe pode conferir os dados e vincular documentos. O cartão identifica quem registrou o pedido e o canal utilizado.

Se a admissão exigir confirmação do cliente, escolha **Solicitar aprovação** no cartão e descreva o que precisa ser aprovado. Na aprovação pendente, use **Decisão recebida fora do portal** para registrar o resultado, quem o comunicou, a data e o canal. Se houver comprovante, informe uma referência. O histórico interno mostra também o colaborador que registrou a decisão.

Na abertura há um [checklist de admissão em PDF](../../src/AccountingOffice.Api/wwwroot/guias/checklist-admissao-clt.pdf) para compartilhar com o cliente. A lista cobre cadastro, condições do contrato, ASO e comprovantes condicionais. O escritório confirma quais documentos cada caso exige e registra pendências no histórico da solicitação.

Em **Solicitações → Solicitar admissão**, informe o nome do trabalhador, o cargo e a data prevista de início. Ao enviar, o portal leva você ao pedido **Admissão — cargo**. Na seção **Arquivos desta solicitação**, abra **Checklist de admissão** para consultar os itens e baixar o PDF. No próprio pedido, use **Anexar comprovante** para enviar e vincular um PDF, PNG ou JPEG em uma só ação. Confira a confirmação, o arquivo vinculado e o registro no histórico. Para um arquivo que já foi enviado, use **Adicionar documento existente**. A equipe identifica as novas admissões na categoria Folha de pagamento. Durante a homologação, use dados fictícios.

No escritório, abra **Clientes → Solicitações** e selecione **Admissões** para ver pedidos de ambas as origens. Use **Admissões pelo escritório** ou **Admissões pelo portal** para ver só a origem escolhida. Ao atualizar um pedido ou alterar seus documentos, a tela mantém o filtro e volta ao cartão. Use **Todas** para ver as demais solicitações ou **Nova admissão** para abrir um pedido pelo escritório.

Em **Clientes → Departamento pessoal**, cada trabalhador aparece com os cargos e as datas previstas de início registrados nas admissões. Use **Abrir pedido** para consultar a solicitação que deu origem ao vínculo. Recontratações com o mesmo cadastro aparecem no mesmo cartão.

Em **Clientes → Departamento pessoal**, o filtro **Trabalhador** localiza um cadastro. Combine com **Comprovantes → Só entregas pendentes** para ver os vínculos que ainda precisam de indicação ou entrega. Use **Limpar filtros** para voltar à lista completa.

No vínculo com retorno aceito, confira se o comprovante está **a indicar**, **pendente de entrega** ou **entregue**. O botão **Entregas pendentes** mostra quantos pedidos em andamento ainda precisam de indicação ou entrega e abre essa lista.

Em um vínculo com retorno aceito, use **Planejar alteração de cargo**. Informe o novo cargo e a data prevista. A previsão aparece sob o vínculo original e fica registrada internamente. O sistema mantém o cargo da admissão e aceita uma previsão ativa por data para cada vínculo. Para corrigir, use **Cancelar previsão**, informe o motivo e registre a nova previsão para a mesma data. A tela mantém a previsão cancelada e o motivo no histórico.

Quando a alteração estiver confirmada no sistema de folha, abra **Registrar confirmação na folha** na previsão correspondente. Informe o protocolo ou a referência, se houver. A previsão fica identificada como confirmada no histórico do vínculo e o cargo original continua registrado na admissão.

No cartão de uma nova admissão, consulte **Dados informados na admissão** para conferir o trabalhador, o cargo e a data prevista de início. Pedidos antigos continuam exibindo os dados na descrição original.

Com o pedido aberto, use **Registrar vínculo previsto**. Escolha criar um cadastro ou selecione um trabalhador já cadastrado no mesmo cliente. O pedido guarda o vínculo com o cargo e a data propostos. Confira o nome selecionado antes de registrar, inclusive quando houver homônimos. O registro fica no histórico interno.

Depois de encaminhar a admissão pelo sistema externo, use **Registrar envio** no cartão e preencha a referência, se houver. Na chegada da resposta, use **Registrar retorno** e escolha **Aceito** ou **Rejeitado**. Após uma rejeição, registre o novo envio quando fizer a correção. O histórico interno guarda cada etapa com autor e horário.

Após um retorno aceito, abra **Indicar comprovante** e selecione a versão de um documento que já está em **Arquivos desta solicitação**. Use o link no cartão para baixar a versão indicada. Para corrigir a seleção enquanto o pedido estiver aberto, use **Substituir comprovante**. A indicação é interna. A publicação no portal usa a ação de entrega em Documentos.

No mesmo cartão, confira se a versão indicada está **a conferir**, **pronta para entrega** ou **entregue**. Use **Abrir documento** para ir direto ao arquivo. Se a indicação apontar para uma versão anterior à mais recente e ela estiver fora da entrega atual, confira a versão pretendida antes de acionar a entrega em Documentos.

Use **Entregas pendentes**, na lista de solicitações do cliente, para localizar admissões em andamento com retorno aceito. Entram nessa lista os pedidos que ainda precisam de indicação de comprovante e aqueles cuja versão indicada ainda precisa ser entregue. Se você trocar a versão por outra ainda sem entrega, o pedido volta à lista.

Se o comprovante foi entregue presencialmente, por mensagem ou por e-mail, use **Registrar entrega fora do portal** no cartão da admissão. Preencha quem recebeu, a data, o canal e, se houver, uma referência da entrega. O registro fica vinculado à versão do comprovante e identifica o colaborador no histórico interno. Para disponibilizar o arquivo no portal, use a ação de entrega em **Documentos**.

Para conferir uma admissão, abra **Arquivos desta solicitação → Conferência do escritório**. Depois de revisar cada grupo, use **Marcar como conferido**. Para corrigir uma marcação, use **Desfazer**. O histórico do escritório registra a ação com autor e horário. Pedidos encerrados e o perfil de consulta mostram a conferência em modo de leitura. O cliente continua consultando a orientação e o PDF em **Checklist de admissão**. Use o comentário do pedido para comunicar ao cliente o que falta.

## Cumprimento de SLA no painel (#210)

**Carteira fiscal → Indicadores da carteira** apresenta compromissos em prazo, atrasados,
cumpridos, descumpridos, cancelados e rotinas iniciadas sem SLA. A taxa considera somente
cumpridos + descumpridos; sem resultados, a ausência de base é explícita. Totais gerais não
mudam só por paginar a distribuição. [Definições](../fiscal-metrics.md),
[roteiro v0.3](../validation-v0.3.md). Seu teste de fim de semana continua pendente de relato.


## SLA e roteiro de homologação (#204/PR #205)

**Rotina fiscal → SLA de liberação** oferece compromisso de data/hora, revisão justificada,
cancelamento/reativação e resultado preservado ao liberar. O [roteiro v0.3](../validation-v0.3.md)
reúne os testes manuais das funcionalidades entregues. A recuperação de SLA/histórico foi exercitada
em PostgreSQL/arquivos reais; construção/execução de containers e homologação do operador continuam
como evidências próprias. Comandos Docker de atualização permanecem iguais.


## SLA de liberação fiscal (#204)

Abra **Rotina fiscal → SLA de liberação**, informe data/hora no fuso indicado e justificativa.
Acompanhamento mostra Em prazo/Em atraso e, ao liberar, registra Cumprido/Descumprido com instante
e autor. Limite exato inclusivo; cancelamento/reativação justificados antes de liberar, versões e
histórico preservados. Perfil Consulta somente leitura. [Guia e teste](../fiscal-routine-sla.md).
Docker mantém os comandos. Nenhum compromisso/resultado é presumido para rotinas antigas.


## Indicadores da carteira fiscal (#208)

Em **Carteira fiscal → Indicadores da carteira**, consulte a situação atual por competência:
não iniciadas, concluídas, abertas, atraso/hoje/sem prazo e distribuição por responsável.
Somente carteira autorizada; totais gerais incluem todas as páginas. Proporção usa iniciadas
como base. As contagens não estimam horas/capacidade nem atraso de conclusões históricas.
[Guia e roteiro](../fiscal-metrics.md). Consulta não altera dados; comandos Docker iguais.


## Testes locais e execução opcional no GitHub (#206)

Os testes passam a ser executados localmente durante o desenvolvimento. Enviar código ou abrir
uma PR não dispara mais o workflow CI no GitHub. A execução remota fica disponível manualmente,
sujeita à franquia/orçamento. Isso não muda como iniciar ou atualizar o sistema em Docker.
[Procedimento de validação](../local-validation.md).


## Dependências para liberação fiscal (#202)

Na rotina já iniciada, abra **Dependências para liberação** e informe uma competência anterior
do mesmo cliente, com justificativa. Ela deverá estar liberada antes da liberação final atual;
a conferência e a resolução de pendências continuam disponíveis. Cancelamento exige motivo e
preserva o histórico. Rotinas liberadas conservam os vínculos. Consulta somente leitura e carteira
vigente. [Guia e teste dirigido](../fiscal-routine-dependencies.md). Comandos Docker iguais.


## Calendário de obrigações (#200)

Abra **Carteira fiscal → Calendário de obrigações** ou o calendário no cadastro do cliente.
Registre competência, vencimento informado, responsável opcional e referência; acompanhe conclusão,
cancelamento e reabertura com motivo e histórico. Filtros por vencimento, situação e responsabilidade
respeitam a carteira; Consulta é somente leitura. [Guia e teste](../fiscal-obligation-calendar.md).
Prazos são informados pelo escritório, sem agenda oficial ou alteração automática da rotina fiscal.

## Automação fiscal mensal (#198)

Como administrador, abra **Preparação da autorização automática → Conferir autorização operacional mensal**.
Confira dia/horário/fuso, responsável, revisão e limite de meses atrasados; confirme o aceite operacional.
O processador começa desligado: a instalação deve habilitar FISCAL_AUTOMATION_ENABLED=true no .env e
recriar o web com os comandos habituais. Preparação/ativação assistida não substituem esse consentimento.
Resultados identificam o sistema; pausa, bloqueios e tentativas ficam visíveis. [Guia e teste](../fiscal-monthly-automation.md).
Homologação manual da #195 e fechamento da v0.3 continuam pendentes.

## Preparação da autorização automática (#196)

Como administrador, abra **Recorrência mensal assistida → Preparação da autorização automática**.
Confira a prévia, informe motivo e confirme expressamente a preparação. Aprovação e revogação
ficam em histórico próprio. A preparação sozinha não agenda nem gera competências. A autorização operacional mensal
é uma confirmação separada, descrita no guia da automação acima.
[Guia e teste dirigido](../fiscal-automation-approval.md). A #195 e a v0.3 continuam abertas.

## Recorrência mensal assistida (v0.3)

Como administrador, abra a rotina fiscal do cliente e use **Recorrência mensal assistida**.
Configure responsável, modelo e próximo mês, confira a prévia e confirme. Cada geração exige
confirmação humana, com recibo e avanço mensal; pode pausar e retomar preservando o mês pendente.
Ativação assistida não agenda tarefas em segundo plano. [Guia e teste dirigido](../fiscal-recurrence.md).

## Modelos fiscais por competência (v0.3)

Administradores publicam modelos por serviço/perfil no catálogo. A equipe autorizada pode
escolher um modelo ou o padrão ao abrir a competência ou gerar um lote, conferindo a prévia.
A rotina conserva origem, revisão e títulos; publicações posteriores não alteram competências
abertas. Se a seleção mudar antes de confirmar, confira a nova prévia.
[Seleção e teste dirigido](../fiscal-model-selection.md), [catálogo](../fiscal-template-catalog.md).

## Planejamento de orientações regulatórias

Está planejada uma base revisada para identificar mudanças relevantes para cada empresa,
com fonte, vigência, explicação e conferência da equipe antes da orientação ao cliente.
Esse recurso ainda não está disponível; nenhuma pesquisa automática ou sincronização de
12 horas está ativa. O desenvolvimento começa por um caso interno de escopo limitado.
Acompanhamento: [#187](https://github.com/ViniciusSilva97/accounting-office/issues/187).

## Recuperação das gravações

A validação automatizada agora restaura gravações, permissões e registros de remoção em
uma instalação de teste separada. O uso normal e os comandos Docker continuam iguais.
Em uma recuperação real, o operador deve restaurar banco e arquivos da mesma cópia e
conferir as permissões antes de liberar acesso. [Guia de validação](../recording-restore-validation.md).


## Remover arquivos de uma gravação

No histórico, o administrador pode abrir **Remover arquivos**, conferir o atendimento e
confirmar a exclusão permanente. Novos acessos são bloqueados; arquivos e quota são
limpos quando não houver transferências em curso. Autoria, recibos e auditoria permanecem.
A exclusão automática por idade fica desligada por padrão. Para testar, use uma gravação
descartável. Guia: [remoção e retenção](../recording-retention.md).


## Situação das gravações locais

Depois do envio, o servidor monta e valida a gravação em segundo plano. Na agenda,
abra **Histórico de gravações** para assistir e baixar mídia validada conforme suas
permissões. O escritório usa **Gerenciar acesso** para liberar assistir e/ou baixar
individualmente a contatos da empresa; participar da sala não concede acesso automático.
Roteiro completo: [histórico de gravações](../recording-history.md).
O roteiro de captura permanece em [teste local de gravação](../local-recording-testing.md).

**Versão do documento:** 1.0  
**Aplicação atual:** v0.2 em desenvolvimento, não autorizada para dados reais

## Finalidade

O Accounting Office será a central web da entidade contábil parceira para organizar clientes,
documentos, solicitações, prazos, entregas, honorários e integrações.

O sistema não substitui a conferência profissional nem os sistemas oficiais de contabilidade,
folha, fiscal e transmissão de obrigações.

## Funcionalidades preservadas na fundação .NET

- criação inicial do escritório e do administrador;
- cadastro de clientes PF e PJ;
- atribuição de responsável;
- checklist automático de onboarding;
- conclusão das tarefas de implantação;
- ativação do cliente após o checklist;
- consulta da trilha de auditoria;
- login individual com sessão protegida;
- recuperação de senha por link temporário;
- painel web de clientes, cadastro e conclusão do onboarding;
- consulta do cliente e da auditoria pela API de desenvolvimento;
- pesquisa global de clientes, solicitações, documentos e arquivos empresariais.
- cadastro de contatos por cliente, com nome, e-mail, telefone e área de atuação.
- convite de acesso para contatos, ativação por senha e MFA obrigatório;
- portal básico limitado à empresa e ao contato vinculados ao convite.
- abertura e acompanhamento de solicitações pelo portal do cliente;
- triagem pela equipe com estado, prioridade, prazo, responsável e histórico.
- envio de documentos pelo portal, classificação, versões, entrega e download autorizado.
- painel do cliente com pendências de atendimento e situação recente dos documentos.
- central segura de atendimento com mensagens e vínculos a solicitações e documentos.
- envio em lote de arquivos analisáveis com fila durável e resultado individual por arquivo.
- painel interno da fila com retomada segura e histórico de tentativas.

A interface atual é mínima e serve para validar o fluxo da v0.1. Ela ainda não representa a
experiência definitiva nem autoriza uso em ambiente público ou com dados reais.

O fluxo foi verificado automaticamente desde a criação do escritório até a ativação do cliente e a
consulta da auditoria. Essa validação confirma o comportamento da versão, mas não substitui os
controles de segurança necessários ao piloto.

## Acesso

Somente pessoas autorizadas pela entidade parceira poderão utilizar o sistema. Cada usuário deve
usar sua própria conta e não compartilhar credenciais.

Os papéis atuais são:

- `ADMIN`: administração do escritório;
- `ACCOUNTANT`: operação contábil autorizada;
- `ANALYST`: execução das tarefas atribuídas;
- `VIEWER`: consulta conforme permissão.

## Primeiro acesso

1. abrir `/setup` uma única vez;
2. preencher os dados fictícios do escritório e do administrador;
3. criar uma senha com ao menos dez caracteres, maiúscula, minúscula, número e símbolo;
4. entrar em `/account/login` com o e-mail administrativo.

## Gerenciar a equipe

No menu **Equipe**, selecione um colaborador para ver o perfil, a situação da conta e os
clientes atribuídos. Depois de salvar o acesso, atribuir ou remover um cliente, a tela volta
ao mesmo colaborador.

Use **Novo colaborador** para gerar o link da primeira senha. Copie o link exibido na
confirmação e envie-o por um canal seguro. Enquanto a conta aguarda ativação, **Gerar novo link**
emite outro e invalida o anterior.

## Autenticação em duas etapas da equipe

Administradores e colaboradores podem ativar a proteção da própria conta pelo menu
**Segurança**.

1. Digite a senha atual e selecione **Iniciar configuração**.
2. No aplicativo autenticador, leia o QR Code ou adicione a chave manualmente.
3. Digite novamente a senha e informe o código do aplicativo para ativar.
4. Guarde os oito códigos de recuperação em um local seguro. Eles aparecem na confirmação.

No próximo login, depois da senha, digite um código do autenticador. Se estiver sem o
aparelho, escolha a opção de recuperação e informe um dos códigos guardados. Cada código
pode ser usado uma vez. Em **Segurança**, a senha e um código do autenticador permitem
gerar uma nova lista, revogando a anterior. A ativação e a regeneração encerram as
outras sessões da sua conta.

## Recuperar uma senha esquecida

1. na entrada, selecione **Esqueci minha senha**;
2. informe o e-mail usado no sistema;
3. abra o link recebido, válido por 30 minutos e apenas para uma redefinição;
4. crie uma nova senha com ao menos dez caracteres, maiúscula, minúscula, número e símbolo;
5. entre novamente: as sessões anteriores foram invalidadas.

A confirmação mostrada pelo sistema é a mesma para e-mails cadastrados e desconhecidos. Essa
proteção impede a consulta pública da lista de usuários. Em desenvolvimento local, a mensagem fica
na caixa de saída protegida do contêiner; em servidor, o envio deve usar SMTP configurado pela
equipe técnica.

Se o e-mail estiver indisponível, somente quem possui acesso administrativo ao servidor poderá
executar a recuperação de emergência. A senha nunca é enviada por e-mail nem exibida nos logs.

## Fluxo atual de cadastro e onboarding

1. entrar com uma conta autorizada;
2. acessar a área de clientes;
3. cadastrar os dados básicos da empresa ou pessoa;
4. o primeiro fluxo atribui automaticamente o usuário atual como responsável;
5. revisar as tarefas de onboarding geradas;
6. concluir cada tarefa com a evidência necessária;
7. o sistema ativa o cliente automaticamente após as seis tarefas;
8. consultar o histórico pela API quando necessário.

## Contatos do cliente

Na página de detalhes do cliente, a equipe pode registrar contatos das áreas de sociedade,
financeiro, recursos humanos, operação ou outra. O e-mail é normalizado e não pode ser repetido no
mesmo cliente. A inclusão fica registrada na auditoria.

### Convidar um contato ao portal

1. abra o cliente e localize o contato ativo;
2. selecione **Gerar convite do portal**;
3. copie imediatamente o endereço exibido: o token bruto não fica disponível novamente;
4. envie o endereço ao destinatário por um canal seguro e separado;
5. o convite expira em 24 horas e só pode ser usado uma vez;
6. o contato cria uma senha forte e lê o QR Code em um aplicativo autenticador;
7. o portal só é liberado após a validação do primeiro código MFA.

O sistema mostra os códigos de recuperação uma única vez após a ativação. O contato deve guardá-los
fora do computador usado para acessar o portal. Caso o QR Code não possa ser lido, a mesma tela
oferece a chave para cadastro manual. O QR Code é produzido pela própria aplicação e não envia a
chave a serviços externos.

### Recuperar o acesso ou trocar o autenticador

- na confirmação em duas etapas, escolha **Usar código de recuperação** se estiver sem o
  autenticador;
- digite um código guardado; ele será invalidado imediatamente após o uso;
- depois de entrar, abra **Segurança** para verificar quantos códigos restam;
- para gerar oito códigos novos, confirme novamente a senha e um código atual do autenticador;
- a regeneração revoga todos os códigos antigos, inclusive os ainda não utilizados;
- para trocar de aparelho, escolha **Trocar autenticador** e confirme senha e código atual;
- a troca revoga a configuração anterior e bloqueia o portal até o novo QR Code ser confirmado.

Os códigos e o QR Code são segredos. Não tire capturas de tela, não os envie por mensagem e não os
guarde junto da senha. Se algum deles tiver sido exposto, regenere os códigos ou troque o
autenticador imediatamente.

Os códigos de recuperação do autenticador substituem apenas o segundo fator. Eles não substituem
a senha e não servem para criar uma nova.

## Documentos

### Enviar pelo portal

1. entre no portal e selecione **Abrir documentos**;
2. informe um título, a categoria e, se aplicável, a competência;
3. escolha um arquivo PDF, PNG ou JPEG de até 10 MB;
4. selecione **Enviar documento**;
5. acompanhe na mesma página o estado e as versões disponíveis.

O sistema confere o conteúdo real do arquivo; apenas trocar a extensão não transforma um arquivo
inválido em PDF ou imagem. Durante o desenvolvimento, envie somente documentos fictícios.

### Conferir e entregar pelo escritório

1. abra o cliente e selecione **Abrir documentos**;
2. se o documento estiver **Recebido**, revise o título, a categoria e a competência e selecione **Iniciar conferência**. O botão salva a classificação, mesmo quando os campos já estão corretos;
3. se necessário, armazene uma nova versão corrigida;
4. confira o arquivo e selecione **Concluir análise**;
5. o documento muda para **Análise concluída** e fica pronto para entrega;
6. selecione **Entregar ao cliente**;
7. a versão mais recente passa a ficar disponível no portal e o documento sai de **Documentos pendentes** no Painel.

Vincular o arquivo a uma solicitação ou resolver o pedido não altera a situação do documento. O Painel indica a próxima ação de cada pendência.

O sistema não permite entregar um documento ainda em conferência. Alterar a classificação ou
adicionar uma versão depois da conclusão inicia uma nova análise antes da próxima entrega.

O cliente continua vendo os arquivos que enviou e somente as versões do escritório formalmente
entregues. Versões internas ainda em conferência não aparecem no portal. O histórico informa quem
enviou, classificou, versionou e entregou, sem permitir alteração das versões antigas.

O portal básico mostra somente a empresa e o contato vinculados à identidade autenticada. O cliente
não escolhe um identificador na URL ou no formulário. Acesso às rotas internas do escritório é
bloqueado pela política de autorização.

Essa separação também vale para solicitações, documentos, arquivos analisáveis e atendimentos. Se
um endereço ou identificador de outro cliente for informado manualmente, o backend repete a
autorização e recusa a operação; a interface não é usada como barreira de segurança.

## Solicitações

O contato autenticado pode abrir **Solicitações** no menu do portal e informar:

- tipo: geral, documento, fiscal, contábil ou folha de pagamento;
- prioridade normal, alta ou urgente;
- título e descrição da necessidade.

O pedido começa como **Aberta**. A equipe pode assumir o atendimento, ajustar a prioridade,
estabelecer um prazo e mudar o estado para **Em andamento**, **Aguardando cliente**, **Resolvida**
ou **Cancelada**. O portal mostra as alterações sem permitir que o contato escolha ou consulte outra
empresa.

Cliente e equipe podem trocar comentários visíveis no histórico enquanto a solicitação estiver
aberta. Quando uma decisão for necessária, a equipe descreve o que precisa ser aprovado; a
solicitação muda para **Aguardando cliente** e não pode ser encerrada até o contato aprovar ou
rejeitar. A decisão fica registrada com autoria e horário e devolve a solicitação para **Em
andamento**.

Ao enviar um comentário, a equipe também pode selecionar **Notificar colega**. A lista contém
somente membros ativos que podem consultar aquele cliente. O colega recebe uma notificação no
painel e o histórico interno identifica quem foi avisado; o cliente vê o comentário, mas não recebe
o nome nem o identificador da pessoa mencionada.

Comentários e decisões não podem ser editados ou excluídos. Nesta etapa, use somente informações
fictícias e não inclua dados pessoais, senhas, tokens ou outros segredos.

### Relacionar documentos a uma solicitação

Uma solicitação aberta pode reunir documentos que já estejam cadastrados para a mesma empresa:

1. envie o arquivo pela área **Documentos**, caso ele ainda não exista;
2. abra **Solicitações** e encontre o atendimento;
3. em **Documentos relacionados**, escolha o arquivo e selecione **Vincular**;
4. acompanhe o estado do documento sem sair do contexto da solicitação.

O escritório também pode relacionar um arquivo como documento de apoio, documento solicitado ou
entrega. A página do documento mostra as solicitações ativas relacionadas. Desvincular remove
somente a relação atual: o arquivo não é apagado e a linha do tempo continua mostrando quem criou
e encerrou o vínculo.

Para entregar um arquivo novo sem sair da solicitação, o escritório pode abrir **Enviar novo
documento ao cliente**, preencher título, categoria e competência, selecionar o arquivo e usar
**Enviar e vincular**. Essa ação cria o documento, libera a versão no portal do cliente e registra
automaticamente o vínculo como **Entrega do escritório**. Se qualquer etapa falhar, nem o documento
nem o vínculo são gravados.

O cliente pode desvincular apenas relações criadas pelo próprio contato. A equipe autorizada pode
administrar todos os vínculos do cliente. Solicitações resolvidas ou canceladas permanecem somente
para consulta e não aceitam novos vínculos.

## Atendimento seguro

O menu **Conversas** do portal permite conversar diretamente com o escritório sem transferir o
conteúdo para aplicativos externos. Ao iniciar uma conversa, informe o assunto e a mensagem. Se a
dúvida estiver ligada a uma solicitação ou documento já cadastrado, selecione o item correspondente.
O sistema guarda somente a referência: o arquivo continua protegido na área de documentos.

O estado informa quem precisa agir:

- **Aguardando escritório:** a última mensagem relevante veio do cliente;
- **Aguardando você:** o escritório respondeu e espera o cliente;
- **Encerrado:** a conversa permanece disponível para consulta, mas não recebe mensagens.

Mensagens, encerramentos e reaberturas são acrescentados ao histórico com autoria e horário. Eles
não podem ser editados ou excluídos. A equipe acessa a conversa na página do cliente e os membros
responsáveis recebem notificação quando um atendimento é aberto ou recebe nova resposta do cliente.

As mensagens agora são atualizadas automaticamente; isso não promete resposta imediata da equipe nem mostra fila ou presença. Não
envie senhas, tokens, certificados ou códigos de autenticação. O WhatsApp poderá continuar como
alternativa para pedir contato, mas documentos e decisões profissionais devem permanecer no
sistema.

## Painel operacional e notificações

Quando a equipe técnica habilita os alertas fiscais, o responsável recebe uma notificação
quando uma rotina aberta vence hoje e outra quando o prazo está em atraso. O sistema usa
o fuso do escritório e considera clientes ativos ou em onboarding. O destinatário precisa
estar ativo e manter acesso de alteração ao cliente.

O aviso mostra o prazo registrado e abre a competência correspondente. O mesmo alerta
é emitido uma vez por rotina, prazo, destinatário e situação. Marcar como lido mantém
esse controle. Um novo prazo elegível ou um novo responsável pode receber um novo aviso.
Confira o planejamento atual ao abrir a rotina.

Se o escalonamento estiver habilitado, os administradores ativos recebem avisos de rotinas
que vencem hoje ou estão em atraso e estão sem responsável habilitado. Isso inclui ausência
de responsável, membro inativo, perfil de consulta ou perda de acesso ao cliente.

O link abre a competência para a administração revisar o planejamento e atribuir um
responsável com permissão de alteração. O envio revalida essa atribuição. Cada administrador
recebe seu próprio aviso, com controle de repetição por rotina, prazo e situação.


Depois do login, a equipe entra em **Painel**, que reúne:

- notificações ainda não lidas;
- solicitações ativas, atrasadas ou aguardando resposta do cliente;
- documentos recebidos ou em análise que ainda não foram entregues;
- atalhos para abrir o cliente e tratar cada pendência.

Uma notificação aparece para cada membro atualmente atribuído ao cliente quando o contato abre uma
solicitação, escreve um comentário, responde a uma aprovação ou envia um documento. Selecione o
título para abrir o fluxo correspondente ou **Marcar como lida** para retirar o destaque. A leitura
é individual: marcá-la não altera a visão de outro membro.

Uma menção em comentário é diferente: ela cria uma única notificação para o colega selecionado e
leva diretamente às solicitações daquele cliente.

O painel mostra apenas clientes que a conta pode acessar. Administradores veem o escritório todo;
os demais membros veem somente suas atribuições ativas. A notificação não armazena uma segunda
cópia do comentário, da descrição ou do nome do arquivo.

## Painel do cliente

Ao entrar no portal, o contato encontra um resumo da empresa vinculada com:

- quantidade de solicitações ativas e das que aguardam sua resposta;
- quantidade de documentos ainda em tratamento e já entregues;
- até cinco solicitações abertas, priorizando as que dependem do cliente;
- até cinco documentos recentes, mantendo os não entregues no início da lista;
- atalhos para abrir uma solicitação, enviar um documento ou administrar a segurança da conta.

Os números e as listas usam os mesmos dados das páginas de solicitações e documentos. O painel não
aceita um cliente informado pela tela: o vínculo vem da sessão e o contato ativo é revalidado antes
de cada consulta.

## Pesquisa global

Membros do escritório encontram a barra **Pesquisar** no cabeçalho. A página permite pesquisar em
todos os registros ou limitar o resultado a cliente, solicitação, documento ou arquivo empresarial.
A pesquisa aceita palavras incompletas e pequenos erros de digitação.

Arquivos analisados também podem ser encontrados por termos operacionais. Exemplos: **nota
fiscal**, **cupom fiscal**, **transporte**, **serviços**, **controle de ponto**, **jornada**,
**extrato bancário**, **remessa** e **retorno**. Esses termos são vinculados ao formato reconhecido;
o sistema não pesquisa dentro do conteúdo nem indexa chaves, contas, pessoas, lançamentos ou
mensagens da análise.

Cada colaborador recebe somente resultados dos clientes aos quais já possui acesso. A pesquisa não
lê o conteúdo integral dos arquivos e não substitui as telas de histórico. Se o serviço de busca
estiver temporariamente indisponível, cadastros, solicitações, uploads, análises e downloads
continuam funcionando normalmente.

## Durante uma cópia de segurança

A equipe técnica pode programar uma cópia diária em um horário combinado. Nesse horário,
o portal é pausado e os contêineres que estavam ligados são religados ao término da tentativa.
Se houver uma falha, a equipe técnica recebe o erro no registro do agendador e pode repetir
a cópia manualmente.

A equipe técnica pode pausar o portal enquanto prepara uma cópia. Se o portal estiver
indisponível durante essa janela, aguarde a reabertura. Se o envio de um documento foi
interrompido, confira a lista de documentos antes de tentar novamente.

## Resumo do escritório

Abra **Resumo do escritório** no menu da equipe para consultar prazos fiscais em atraso e de hoje,
solicitações pendentes e arquivos com falha de processamento da sua carteira. Cada seção mostra
até cinco itens, com links para os registros de origem.

Em **Mensagens não lidas dos clientes**, confira o total da sua conta e até cinco conversas
com as mensagens não lidas mais recentes. O link abre a conversa correspondente. Na conversa,
use **Marcar mensagens como lidas** para confirmar até 200 mensagens por vez. A mensagem de
abertura também entra nessa contagem. Cada colaborador tem sua própria confirmação.

Abrir a conversa permite conferir as mensagens antes de confirmar a leitura. Se chegar uma
mensagem durante a confirmação, ela continua pendente. Na primeira utilização, mensagens
anteriores que ainda não tenham confirmação nessa conta aparecem como não lidas.

## Limitações e segurança

- utilizar somente dados fictícios até a liberação formal do piloto;
- não expor a fundação atual à internet;
- tratar o endereço de convite e os códigos de recuperação como segredos;
- conferir informações antes de qualquer decisão profissional;
- não inserir certificados, tokens, senhas ou segredos no sistema atual;
- não considerar o sistema atual como motor oficial de folha, fiscal ou contabilidade;
- comunicar falhas ao responsável técnico e manter procedimento alternativo para rotinas críticas;
- a disponibilidade e o suporte dependerão do contrato firmado com a entidade autorizada.

Ao comunicar uma falha, informe a tela e o horário aproximado. Se a resposta mostrar um
`requestId`, envie esse identificador para ajudar a equipe técnica a localizar a falha.

## Próximas versões

O roteiro de evolução inclui portal do cliente, documentos, solicitações, rotinas, departamento
pessoal, fiscal, contábil, integrações e honorários. Este guia será ampliado junto com cada fluxo
entregue.

## Conferência da v0.2 em desenvolvimento

O [roteiro de homologação](../validation-v0.2.md) reúne os cenários dos dois portais para validar a
versão com dados fictícios. Registre o resultado observado e eventuais falhas; a aprovação dos
testes automáticos não significa que a conferência manual já foi realizada.

## Equipe do escritório

Administradores encontram **Equipe** no menu. Para preparar uma segunda conta:

1. informe nome e e-mail fictícios e escolha o perfil;
2. use **Cadastrar e gerar link**;
3. copie o link exibido uma única vez e entregue ao colaborador por canal seguro;
4. o colaborador abre o link, define a própria senha e entra no login do escritório;
5. na área Equipe, atribua os clientes que ele poderá consultar;
6. abra uma solicitação desse cliente e selecione o colega em **Notificar colega**.

O link usa a tela de redefinição de senha, expira em 30 minutos e perde validade após o uso.
Se expirar, **Gerar novo link** invalida o anterior enquanto a conta não tiver senha. Contas já
ativadas usam **Esqueci minha senha**; o administrador não define nem consulta a senha do colega.
Em ambiente local, o link aponta para localhost e pode ser testado em janela anônima na mesma
máquina. Não exponha o ambiente de desenvolvimento à internet.

Administradores acessam todos os clientes. Contador, Analista e Consulta dependem de atribuição;
Consulta não pode alterar os dados. Atribuir um cliente não troca o responsável de solicitações
existentes. Repetir uma atribuição não duplica o vínculo.

### Consultar o estado dos serviços

Em **Equipe → Estado dos serviços**, o administrador pode conferir se o banco de dados
e a pesquisa global estão disponíveis. **Desativada** indica que a pesquisa foi desligada
na configuração do ambiente. Se a pesquisa estiver **Indisponível**, informe a equipe
técnica. Use **Verificar novamente** para fazer uma nova consulta.

### Alterar ou encerrar acessos

Em Equipe, escolha o perfil e a situação (Ativo/Inativo) e use **Salvar acesso**. Uma alteração
invalida as sessões e os links anteriores do colaborador; ele deve entrar novamente. Conta inativa
não consegue entrar, mesmo que redefina a senha. Para conta ainda sem senha, gere outro link após
alterar o acesso.

Use **Remover acesso a este cliente** para encerrar uma atribuição. O histórico permanece e uma
nova atribuição pode ser concedida depois. Administradores têm acesso global: para restringi-los
a clientes específicos, primeiro altere o perfil.

O sistema impede desativar ou rebaixar o último administrador ativo com conta ativada. Um convite
administrativo ainda não ativado não conta como substituto. Ao alterar seu próprio perfil, sua
sessão também será invalidada.

Reativar conserva as atribuições existentes. Revise-as antes de reativar. Essas operações não
transferem automaticamente tarefas, solicitações ou atendimentos; revise os responsáveis
separadamente. A homologação do piloto exige tornar a autenticação em duas etapas
obrigatória para a equipe. Use dados fictícios.

## Ajustes após homologação da v0.2

Solicitações internas mostram o nome do responsável, inclusive de membros inativos, preservando a identificação histórica. Painéis, solicitações e atendimentos apresentam horários no fuso configurado do escritório. A tela de acesso negado retorna ao portal para contatos externos, ao painel para a equipe e ao login para visitantes.

O responsável confirmou todos os cenários do roteiro funcional; isso não libera produção. Consulte [o registro de homologação](../validation-v0.2.md).

## Chat ao vivo, sons e aplicativo instalável

Atendimentos e contadores agora se atualizam automaticamente durante a sessão. A opção
**Som e app** permite escolher entre três toques, testar o áudio e ajustar o volume.
O Empreende Conecta pode ser instalado pelo navegador compatível no computador ou celular.
A instalação não concede permissão de notificação nem disponibiliza documentos offline.
Web Push é opcional e precisa ser configurado no servidor e autorizado no dispositivo.

Veja como usar, instalar e testar no [guia do incremento](../live-chat-installation.md).

O envio do chat também funciona no acesso de desenvolvimento pelo IP HTTP da rede local,
como no celular conectado ao Wi-Fi. Isso não habilita instalação ou Web Push nesse endereço.

## Mensagens não lidas por contato

O portal mostra o total de mensagens não lidas em **Conversas**, ao lado do acesso a **Pendências**. Em Conversas, cada resposta
do escritório ainda não confirmada aparece como **Não lida**. Use **Marcar mensagens como lidas**
na conversa para registrar a leitura na sua conta; os demais contatos mantêm seu próprio contador.

Abrir ou atualizar a página não registra leitura automaticamente. O botão confirma apenas as
mensagens exibidas quando o formulário foi carregado, até 200 por vez. Respostas que chegarem
durante a confirmação continuam não lidas. O histórico e os rascunhos permanecem preservados.
Essa confirmação organiza seu portal; não envia um recibo de leitura ao escritório.

## Carteira Fiscal

Use as visões por competência, hoje, em atraso, próximos sete dias ou agenda de prazos. Ajuste os filtros disponíveis e selecione **Abrir rotina** na linha da empresa. O link **Voltar à Carteira Fiscal**, no topo da rotina, retorna à visão, à competência e aos filtros usados para abri-la. Em **Ferramentas fiscais**, estão as ações complementares liberadas para seu perfil.

## Rotina fiscal por competência

Em **Reconciliação por arquivos**, selecione a competência e os dois CSVs que deseja comparar. O resultado destaca valores diferentes e documentos presentes em apenas um arquivo. Para experimentar, baixe os dois exemplos na tela e selecione dezembro de 2026. O resultado esperado tem um registro igual, um valor divergente e um documento exclusivo em cada arquivo. A comparação é uma prévia para conferência.

Depois de registrar a apuração, classifique a guia como **Fiscal**, informe a competência e use **Concluir análise** em **Documentos**. Volte à rotina e abra **Entregas fiscais fora do portal**. Escolha a versão enviada, informe o destinatário, a data e o canal. Para conferir, use **Baixar versão entregue**. Esse registro documenta o envio já realizado pelo escritório. A disponibilização de arquivos no portal continua em Documentos.

Depois de concluir a apuração no sistema externo, abra a competência liberada e use **Registrar apuração externa**. Informe o protocolo ou a referência, se houver. A rotina mostra a data do registro e o histórico identifica quem registrou a apuração.

Na carteira, abra o cliente e selecione **Abrir rotina fiscal**. Escolha o mês, consulte a
competência e clique em **Iniciar rotina fiscal**. A equipe conclui, em ordem, a conferência
dos documentos recebidos, a resolução das pendências e a liberação para apuração externa.
Confira os documentos do cliente antes de confirmar cada etapa. O checklist registra a
conferência manual e a autoria de cada ação. Cada mês tem seu próprio progresso.

Administradores e membros com acesso de alteração ao cliente podem avançar as etapas.
Membros com perfil de consulta podem acompanhar as competências dos clientes atribuídos.


Depois de iniciar a rotina, escolha um **Responsável** e um **Prazo interno** em **Salvar
planejamento**. Os dois campos são opcionais. O painel mostra **Em atraso** quando o prazo
passou e ainda há etapas pendentes. O responsável é a referência de acompanhamento.
As permissões da carteira determinam quem pode concluir etapas.

Em **Documentos fiscais da competência**, abra a ficha de cada documento classificado
como fiscal no mês escolhido. Para incluir um documento na lista, informe a competência
e a categoria **Fiscal** na ficha. Os arquivos de importação empresarial seguem sua
seção própria no cadastro de documentos.


Em **Pendências da competência**, descreva o item que a equipe precisa resolver e selecione
**Registrar pendência**. Depois de tratar o problema, clique em **Resolver pendência**. O checklist
permite conferir os documentos enquanto há itens abertos. A conclusão da etapa de pendências e a
liberação para apuração exigem que todos os itens estejam resolvidos. Se aparecer um novo problema
antes da liberação, registre-o na mesma competência. A lista conserva os itens já resolvidos.

### Revisor da liberação fiscal

Na rotina de uma competência ainda aberta, use **Revisor da liberação (opcional)** e
**Salvar revisor**. Escolha um membro ativo com permissão de alteração ao cliente,
diferente do responsável. O revisor pode executar as demais etapas, mas sua designação
reserva a ele a liberação final. A sequência das etapas e o bloqueio por pendências continuam.

Sem revisor, a equipe com permissão de alteração mantém o fluxo atual. Essa mesma equipe
pode substituir ou remover o revisor antes da liberação; cada mudança fica no histórico.
O formulário do revisor é separado do planejamento para que alterar o prazo não apague
a designação. Não é possível escolher como responsável a pessoa já designada como revisor.

Se o revisor perder acesso, ficar inativo ou passar ao perfil de consulta, a liberação
fica bloqueada até a equipe atualizar a designação. Depois da liberação, o revisor não
pode ser alterado. O histórico informa quem mudou a configuração e qual revisor foi escolhido.

### Carteira fiscal

Na lista de **Clientes**, abra **Carteira fiscal**, escolha uma competência e filtre pela situação.
Os totais consideram o filtro de responsável. A lista mostra as rotinas do filtro escolhido, com
progresso, prazo interno e responsável. Clique no nome do cliente para abrir a rotina no mesmo mês.

A visão inclui os clientes da sua carteira com atendimento em implantação ou ativo. Clientes
suspensos ou encerrados aparecem quando já têm uma rotina na competência consultada.

Em **Responsável**, escolha **Todos**, **Minhas rotinas** ou **Sem responsável**. A seleção
funciona junto com a situação e também na agenda de prazos. **Minhas rotinas** considera o
responsável salvo no planejamento. **Sem responsável** inclui clientes com rotina ainda
não iniciada na visão por competência.

### Gerar rotinas para vários clientes

Abra **Carteira fiscal → Gerar rotinas por competência**, escolha o mês e use
**Conferir clientes**. A prévia mostra os clientes ativos ou em onboarding da sua carteira
para os quais você possui permissão de alteração. As rotinas já iniciadas têm um link
para a competência.

Marque até 100 clientes e selecione **Confirmar geração para os selecionados**. O sistema
usa os títulos atuais do checklist do escritório e informa quantas rotinas foram criadas.
Depois, abra cada rotina para definir prazo e responsável. A repetição da geração preserva
o planejamento e as etapas das rotinas existentes.

### Agenda de prazos fiscais

Na **Carteira fiscal**, abra **Ver agenda de prazos**, escolha o **Mês do prazo** e selecione
**Consultar**. A agenda lista as rotinas da sua carteira com prazo interno naquele mês, em
ordem de vencimento. A coluna **Competência** indica o período de cada rotina. O nome do
cliente abre essa competência.

Use **Situação** para filtrar, por exemplo, somente as rotinas em atraso. Rotinas sem prazo
podem ser consultadas em **Ver por competência**.

Em **Próximos 7 dias**, consulte as rotinas em aberto com prazo de hoje até seis dias
adiante, inclusive na virada do mês. O intervalo usa o fuso do escritório. A visão
mantém o filtro **Responsável** e os links para as competências de origem.

### Justificar um atraso

Na rotina fiscal da competência, a seção **Justificativas de atraso** permite registrar
o motivo quando a rotina estiver aberta e o prazo interno já tiver passado no fuso do
escritório. Membros com permissão de alteração podem preencher até 1.000 caracteres e usar
**Registrar justificativa**.

Cada registro mostra o autor, o horário e o prazo vigente naquele momento. A rotina exibe
até cinco justificativas recentes. Use **Ver histórico da competência** para consultar
os eventos correspondentes entre os cem registros recentes.

Uma nova justificativa acrescenta um registro ao histórico. O andamento das etapas e o
planejamento continuam sendo controlados pelas ações da rotina. Um replanejamento posterior
preserva o prazo registrado em cada justificativa.

### Evidências da conferência

Na rotina de uma competência iniciada, abra **Evidências da conferência**. A lista de
documentos disponíveis mostra a versão mais recente dos documentos fiscais do cliente
classificados para aquele mês. Use **Conferir versão** antes de **Registrar como evidência**.

O registro guarda exatamente a versão exibida na tela, seu autor e horário. Se alguém
enviar outra versão enquanto a página está aberta, sua escolha continua sendo a versão
que você conferiu. A nova versão não substitui automaticamente a evidência anterior.
**Baixar versão registrada** abre o download autorizado daquele arquivo.

Antes da liberação, a equipe com permissão de alteração pode usar **Retirar evidência**.
O registro anterior permanece visível com autor e horário da retirada; nenhum arquivo é
apagado. Para registrar novamente a mesma versão, use uma nova ação na lista disponível.
Depois da liberação, os registros ficam somente para consulta. Usuários de consulta não
podem registrar nem retirar evidências.

Se a categoria ou competência do documento mudar depois, a evidência continua vinculada
à versão original e a tela informa a mudança de classificação. As evidências são opcionais
e não representam validação automática do conteúdo fiscal.

### Histórico da rotina fiscal

Na rotina iniciada, selecione **Ver histórico da competência** para consultar quem iniciou,
planejou e concluiu cada etapa, com data e hora no fuso do escritório. A tela exibe até 100
registros recentes do mês selecionado e o prazo e responsável registrados em cada planejamento.


### Padrão do checklist fiscal

Administradores podem abrir **Carteira fiscal → Editar padrão fiscal** e salvar os nomes das
três etapas do escritório. A ordem continua sendo conferência, pendências e liberação.
Novas rotinas que escolherem o padrão usam a revisão conferida na prévia. A seleção do
catálogo tem revisão por competência. Rotinas já iniciadas conservam nomes e origem.





## Histórico do padrão fiscal

Em Carteira fiscal → Editar padrão fiscal, o administrador pode consultar até 20 revisões
recentes com os títulos, o autor e o horário local do escritório. Cada alteração real gera
uma revisão; salvar novamente os mesmos títulos mantém a revisão atual.

Novas competências que escolherem o padrão usam a revisão mais recente conferida na prévia.
As rotinas já abertas mantêm seus títulos e sua origem. Uma rotina anterior à implantação pode mostrar
“Modelo sem revisão registrada”; seus dados não foram alterados. A sequência continua com
três etapas. Modelos por serviço/perfil e seleção por competência estão disponíveis; geração
recorrente supervisionada continua como próxima fatia da v0.3.



## Solicitar e confirmar um horário

No portal, abra Agendamentos ou use Solicitar horário para este atendimento na conversa.
Escolha a conversa e sugira uma data/hora no fuso do escritório. O atendimento dura 30 minutos
e pode ser solicitado para os próximos 90 dias. A solicitação aguarda confirmação; ela ainda
não reserva o horário. Você continua usando o chat normalmente.

Na área do escritório, Agenda reúne os pedidos da carteira. Confirmar e atender coloca o
compromisso na agenda de quem confirmou. O sistema bloqueia sobreposição com outros clientes
desse atendente. A confirmação aparece ao consultar a agenda. Não há convite ou aviso automático
novo nesta etapa.

O solicitante pode cancelar pelo portal, e a equipe autorizada pode cancelar pelo escritório,
antes de o horário começar. Para remarcar, cancele e solicite outro horário. A consulta prioriza
próximos compromissos ativos e mostra até 100 registros, incluindo os últimos sete dias.
A recepção e a sala com conversa e documentos estão disponíveis conforme descrito a seguir. A chamada de vídeo será uma entrega posterior.



## Chegar à recepção e iniciar o atendimento

Depois da confirmação, o contato que solicitou o horário encontra Estou na recepção em
Agendamentos, desde 10 minutos antes até o fim do horário marcado. Registre a chegada e use
Atualizar recepção para acompanhar a situação. O chat vinculado continua disponível.

Na Agenda do escritório, somente o responsável que confirmou pode usar Admitir cliente, a
partir do início marcado e depois da chegada. Ao terminar, use Encerrar atendimento. Os horários
de chegada, admissão e encerramento ficam registrados. Um atendimento encerrado não reabre.

Se precisar cancelar antes do início, o cancelamento também fecha a espera. Janela encerrada
não significa que a equipe registrou conclusão ou ausência. A conversa permanece acessível na área
de atendimento; a sala integrada depende da admissão e do horário, conforme descrito a seguir.


## Usar a sala de atendimento

Depois da admissão, o contato solicitante e o responsável designado encontram **Entrar na sala**
na agenda, durante os 30 minutos marcados. A sala reúne a conversa existente e os documentos
da empresa. No celular, os documentos aparecem abaixo da conversa. As mensagens continuam no
mesmo histórico e os downloads identificam exatamente a versão consultada.

O cliente consulta seus envios e as versões entregues pelo escritório. Versões internas só aparecem
para a equipe autorizada. Entrar na sala não entrega arquivos nem altera permissões. Para enviar
ou entregar uma nova versão, continue usando a área de documentos.

Com a atualização ao vivo disponível, novas mensagens aparecem automaticamente e o rascunho
é preservado. A sala também verifica sua disponibilidade a cada três segundos enquanto a página
está visível. Sem JavaScript, use Atualizar sala e os formulários normais.

O responsável pode Encerrar atendimento dentro da sala. O encerramento, o fim do horário ou a
perda de acesso bloqueiam novas consultas, envios e downloads pela sala. A atualização automática
remove o conteúdo da sala quando o servidor informa o bloqueio. O histórico e os arquivos continuam
nas áreas habituais, conforme suas permissões. A chamada de vídeo depende da ativação descrita a seguir.


## Participar da chamada de vídeo

Com o vídeo ativado pelo escritório, abra a sala admitida e clique **Entrar na chamada**. O navegador
pedirá acesso ao microfone e à câmera. Você pode marcar **Entrar apenas com áudio** antes de entrar.
Use Silenciar microfone, Desligar câmera e Compartilhar tela conforme necessário. O compartilhamento
depende do suporte do navegador; no celular pode não estar disponível.

A chamada recebe o contato solicitante e o responsável designado, com uma aba/dispositivo por
participante. Se já estiver em outra aba, saia da chamada anterior. Ao sair, a câmera, o microfone
e a captura de tela são liberados. Sair da chamada mantém o atendimento e o chat; Encerrar atendimento
fecha a sala para ambos. A conversa e os documentos atualizam sem reiniciar o vídeo.

Se a chamada cair, entre novamente pelo botão. O chat continua disponível como alternativa.
Encerramento, fim do horário ou perda de acesso retiram o participante da chamada quando detectados.
Câmera e microfone só funcionam em uma conexão segura e em navegador compatível. O sistema não
grava áudio ou vídeo nesta versão. A ativação depende da preparação do ambiente pelo escritório.


## Preparar o ambiente para vídeo

O vídeo continua opcional e desligado até a preparação e homologação do servidor. O projeto oferece
um [perfil de homologação](../video-homologation-profile.md) com HTTPS, TURN e diagnóstico. Essa
preparação não substitui testar câmera, microfone e compartilhamento com cliente e atendente em
duas redes. Enquanto o ambiente não estiver habilitado, siga atendendo pelo chat e pelos documentos.


## Vídeo no próprio computador

Para testar a chamada sem servidor ou domínio, use o [perfil localhost](../local-video-testing.md).
Ele ativa vídeo direto apenas no ambiente de desenvolvimento, com cliente e atendente em sessões
separadas do mesmo computador. Permissões, admissão e encerramento continuam sendo exigidos.
Para testar em celular ou entre redes, continue usando o ambiente HTTPS/TURN de homologação.

## Evolução do sistema e melhoria de navegação

O [estado operacional](../project-status.md) distingue funcionalidades disponíveis,
homologação e próximas entregas. A v1.0 é a operação completa de uma competência com
segurança comprovada; a existência de uma tela ou de uma gravação não significa que
todo o fluxo esteja finalizado.

O relato sobre dificuldade com a aba anterior após os aceites foi registrado na
[revisão de navegação #180](https://github.com/ViniciusSilva97/accounting-office/issues/180).
A causa ainda será diagnosticada. Por decisão do responsável, essa melhoria ficará
para depois das funcionalidades, junto à revisão geral de caminhos e acesso.

A gravação enviada passa por finalização/validação em segundo plano; o histórico permite
reprodução/download após Ready e autorização atual, inclusive depois do fim da sala.
Esta organização do planejamento não altera os comandos Docker nem os volumes existentes.

## Processamento da gravação enviada

Após concluir o envio, a aba pode ser fechada: a finalização no servidor pode continuar
e retomar depois de um reinício. Isso não permite fechar a aba enquanto a captura ou o
upload ainda estiver em curso. Arquivo incompleto ou inválido não é aprovado como sucesso.
A interface de histórico usa as gravações Ready já existentes; não é necessário apagar
volumes, refazer os aceites ou gravar novamente um upload completo já validado.

Operação e limites: [finalização privada](../recording-finalization.md).
