# Documentos e arquivos

A central unificada foi entregue pela PR #24. A leitura especializada de NF-e/NFC-e evolui na issue #25.

## Envio automático

O escritório e o cliente usam a tela **Documentos e arquivos**. Não é necessário escolher entre
documento e motor de análise: selecione o arquivo e o sistema decide o fluxo pela extensão.

- PDF, PNG e JPEG tornam-se documentos versionados;
- XML, TXT, CSV, OFX, AFD, AEJ, REM e RET seguem para o motor empresarial.

Título, categoria e competência são opcionais e usados somente em PDF ou imagens. Quando o título
não é informado, o sistema usa o nome do arquivo. Um PDF ou imagem enviado diretamente pelo
escritório é disponibilizado ao cliente.

## Histórico unificado

Documentos e arquivos analisáveis aparecem juntos, em ordem cronológica. Cada item informa seu tipo
e mantém as ações adequadas:

- documentos preservam classificação, versões, solicitações e entrega;
- arquivos empresariais mostram formato, leiaute, resultado da análise e original;
- o mesmo histórico do cliente é consultado pelo escritório e pelo contato ativo.

## Como testar

1. use somente arquivos fictícios ou sanitizados;
2. abra **Documentos e arquivos** no escritório ou no portal;
3. envie um PDF e confirme que ele aparece como **Documento**;
4. envie um XML e confirme que aparece como **Arquivo analisável**;
5. confira os dois itens no outro painel;
6. baixe os originais;
7. repita o mesmo XML e confirme que não surge uma cópia; o sistema informa que o registro original foi mantido.

XML genérico bem-formado recebe o achado `XML_STRUCTURE_VALID`. XML malformado, com DTD ou
entidade externa termina em **Falha controlada**. Formatos sem adaptador ficam preservados como
**Formato ainda não suportado**.

## Teste de NF-e/NFC-e

Use somente `samples/business-files/sample-nfe-4.00.xml`, que contém dados fictícios. Ao enviar,
o sistema deve mostrar **NF-e**, leiaute **4.00** e achados para número, série, emissão, chave
mascarada, emitente, destinatário, totais e protocolo. Os achados usam rótulos em português, sem
expor os códigos técnicos internos. Datas do histórico são exibidas no fuso configurado do
escritório; a emissão da nota aparece em formato legível, por exemplo **21/10/2026 às 10:30**. O resultado **não comprova autorização ou
validade fiscal**: a análise verifica a compatibilidade estrutural com o XSD oficial local da
NF-e/NFC-e 4.00 e extrai informações para conferência humana, mas não verifica criptograficamente
a assinatura, regras tributárias nem a situação atual na SEFAZ.

Uma nota compatível recebe o resultado **Validação XSD** como informação. Uma estrutura
incompatível recebe **Validação XSD** como erro, com quantidade e primeira posição do problema,
sem expor o conteúdo do XML. Se o arquivo já estava armazenado antes dessa melhoria, use
**Reanalisar** no painel do escritório para acrescentar o novo resultado ao histórico.

## Enviar vários arquivos analisáveis

Nos painéis do escritório e do cliente, use **Enviar arquivos analisáveis em lote** quando precisar
enviar vários XML, TXT, CSV, OFX, AFD, AEJ, REM ou RET. O lote aceita até 20 arquivos, com no máximo
10 MB por arquivo e 50 MB no total. PDF e imagens continuam no envio individual, pois seguem o
fluxo de documentos classificados e versionados.

Depois do envio, a confirmação separa arquivos colocados na fila, duplicados e rejeitados. Um item
inválido não impede os demais. Os arquivos aceitos aparecem imediatamente no histórico com o estado
**Na fila** e são analisados em segundo plano; recarregue a página para acompanhar a mudança para
**Analisado**, **Formato ainda não suportado** ou **Falha controlada**. Não envie o mesmo lote outra
vez enquanto houver itens na fila: o conteúdo já recebido permanece salvo mesmo se a aplicação for
reiniciada.

## Acompanhar a fila no escritório

O **Painel de pendências** do escritório apresenta três contadores: arquivos na fila, em
processamento e com atenção. A seção **Processamento e retomada** mostra somente itens operacionais
dos clientes que o usuário pode acessar. O nome do arquivo leva diretamente ao registro na central
do cliente.

O painel também resume a saúde da fila. Um arquivo há mais de 10 minutos em **Na fila** ou há mais
de 30 minutos em **Em processamento** recebe destaque de possível paralisação. Esse aviso não muda
o arquivo nem tenta corrigir o servidor automaticamente: confira o worker, o PostgreSQL e o
armazenamento antes de usar **Tentar novamente**.

Quando o armazenamento não puder abrir um arquivo para análise, o sistema não mostra caminho
físico nem mensagem técnica. Uma falha sanitizada é acrescentada ao histórico e o item passa para
**Requer atenção**. Abra o arquivo e use **Tentar novamente** depois de corrigir a indisponibilidade.
A nova execução reutiliza o original imutável; a tentativa anterior continua no histórico. O
cliente pode consultar a situação, mas não pode iniciar reprocessamento.

O resultado também informa o pacote XSD utilizado. Quando houver atualização governamental, o
sistema poderá manter pacotes anteriores no catálogo e ativar a nova versão após revisão e testes;
nenhum schema é substituído ou baixado automaticamente durante a análise.

## Reanalisar um arquivo

Quando um adaptador receber melhorias, o escritório pode usar **Reanalisar** no item já armazenado.
O sistema reutiliza o original imutável, executa o adaptador atual e acrescenta uma nova análise. O
resultado anterior não é apagado: escritório e cliente podem abrir **Histórico de análises** para
consultar adaptador, versão, horário e achados de cada execução. O portal do cliente é somente para
consulta e não oferece o comando de reanálise.

## Arquivos fiscais relacionados

Quando uma NF-e/NFC-e e um de seus eventos estiverem no histórico do mesmo cliente, o sistema
mostra **Arquivos fiscais relacionados** nos dois itens. A nota aponta para o evento e o evento
aponta para o documento fiscal de origem. A relação funciona mesmo quando o evento é enviado
antes da nota.

O vínculo usa internamente somente um hash da chave de acesso: a chave completa não é exibida
nessa área nem enviada ao índice de pesquisa. Para arquivos armazenados antes deste recurso, use
**Reanalisar** na nota e no evento. Relação automática não significa que o evento foi consultado
ou aplicado na SEFAZ; ela apenas confirma que os XMLs declaram a mesma referência.

## Visualizar uma NF-e/NFC-e

Arquivos NF-e/NFC-e analisados exibem a ação **Visualizar** nos dois painéis. A tela organiza os
dados declarados no XML em identificação, emitente, destinatário, totais, situação informada,
transporte, produtos e pagamentos. CNPJ/CPF, chave de acesso e protocolo permanecem mascarados.

A visualização é montada somente durante a consulta, a partir do original previamente autorizado.
Ela não cria outra versão, não altera o XML e não substitui o documento fiscal. Use **Baixar
original** quando precisar conferir o conteúdo técnico completo.

O texto **Situação informada no arquivo** descreve somente o que está gravado no XML. Ele não
representa consulta atual à SEFAZ nem confirmação de validade fiscal.

## Visualizar um cancelamento de NF-e

Use `samples/business-files/sample-nfe-cancellation-event-1.00.xml`, que contém somente dados
fictícios. O sistema deve reconhecer **Evento de cancelamento NF-e**, leiaute **1.00** e liberar
**Visualizar** para o escritório e para o cliente.

A tela mostra a data e sequência do evento, o ambiente, a NF-e relacionada, o autor, a
justificativa declarada e o retorno registrado no próprio XML. Chave de acesso, CNPJ/CPF e
protocolos permanecem mascarados. O retorno exibido não é uma consulta atual: a tela não envia,
aplica ou confirma o cancelamento na SEFAZ e não modifica a nota relacionada.

## Visualizar uma NFS-e nacional

Use `samples/business-files/sample-national-nfse-1.01.xml`, que possui somente dados
fictícios. O sistema deve reconhecer **NFS-e nacional**, leiaute **1.01**, e oferecer
**Visualizar** nos painéis do escritório e do cliente.

A tela organiza número, competência, processamento, locais, prestador, tomador, descrição do
serviço, tributação municipal e totais. Identificador nacional, CNPJ/CPF/NIF e inscrições
permanecem mascarados.

Esta visualização atende apenas ao padrão nacional. XML de padrões municipais distintos
continuam preservados como XML genérico até receberem adaptador próprio. A tela não substitui
o DANFS-e, não transmite o documento e não consulta o Ambiente de Dados Nacional.

Para o leiaute **1.01**, a análise também exibe **Validação XSD**. O resultado confirma apenas
que a estrutura é compatível com o pacote oficial local
`NFSe-ESQUEMAS_XSD-v1.01-20260209`; ele não valida criptograficamente a assinatura, não executa
todas as regras fiscais e não confirma a situação atual da nota. O leiaute 1.00 continua
reconhecido para leitura, mas é indicado como não validado porque não há pacote ativo para ele.
Arquivos anteriores podem receber essa verificação por **Reanalisar** no painel do escritório.

## Visualizar um CT-e

Use `samples/business-files/sample-cte-4.00.xml`, que contém somente dados fictícios. O sistema
deve reconhecer **CT-e**, modelo **57**, leiaute **4.00**, e oferecer **Visualizar** nos painéis do
escritório e do cliente.

A tela organiza identificação, percurso da prestação, emitente, remetente, expedidor, recebedor,
destinatário, carga, componentes do frete, tributação declarada, protocolo e documentos fiscais
relacionados. Chave, CNPJ/CPF, inscrições e protocolo permanecem mascarados. A impressão pode ser
salva em PDF pelo navegador, mas não substitui o DACTE.

O resultado **Validação XSD** confirma somente que a estrutura geral do elemento CT-e é compatível
com o pacote oficial local `PL_CTe_400_NT2026.004_RTC_1.00`. Ele não valida criptograficamente a
assinatura, não executa todas as regras fiscais, não valida o leiaute específico do modal e não
consulta a situação atual na SEFAZ. CT-e OS modelo 67 e eventos ainda não são suportados por este
adaptador.

## Visualizar um MDF-e

Use `samples/business-files/sample-mdfe-3.00.xml`, que contém somente dados fictícios. O sistema
deve reconhecer **MDF-e**, modelo **58**, leiaute **3.00**, e oferecer **Visualizar** nos painéis do
escritório e do cliente.

A tela organiza identificação, percurso, emitente, veículo, condutores, municípios de
descarregamento, documentos fiscais relacionados, totais e situação informada no XML. Chave,
CNPJ/CPF, inscrição, placa, RNTRC e protocolo permanecem mascarados. A impressão pode ser salva em
PDF pelo navegador, mas não substitui o DAMDFE e não encerra o manifesto.

O resultado **Validação XSD** confirma somente que a estrutura geral do elemento MDF-e é
compatível com o pacote oficial local `PL_MDFe_300b_NT012025_1.03`. Ele não valida
criptograficamente a assinatura, não executa todas as regras fiscais, não valida o leiaute
específico do modal e não consulta a situação atual na SEFAZ.

## Visualizar um AFD de controle de ponto

Use `samples/business-files/sample-afd-004.txt`, que contém somente dados fictícios. O sistema
deve reconhecer **AFD**, leiaute **004**, e oferecer **Visualizar** nos painéis do escritório e do
cliente.

A tela organiza empregador, período, origem declarada, quantidades, marcações de ponto,
movimentações de empregados, ajustes do relógio e eventos sensíveis. CNPJ/CPF, registro do
equipamento, fabricante e CPF dos trabalhadores permanecem mascarados. Para arquivos extensos, a
tabela mostra no máximo 200 marcações e orienta o download do original para conferência completa.

A análise confere estrutura fixa, ordem crescente do NSR, CRC-16/KERMIT dos registros aplicáveis,
hash declarado no tipo 7 e contagens do trailer. **Compatível** significa apenas que essas
conferências técnicas passaram; não confirma a autenticidade da assinatura, a jornada trabalhada
ou a regularidade trabalhista.

O sistema não modifica o AFD, não gera AEJ ou espelho de ponto e não valida ainda o arquivo de
assinatura CAdES `.p7s`. Leiautes anteriores são preservados, mas aparecem como não suportados
nesta primeira versão.

## Visualizar um AEJ de jornada

Use `samples/business-files/sample-aej-002.txt`, que contém somente dados fictícios. O sistema
deve reconhecer **AEJ**, leiaute **002**, e oferecer **Visualizar** nos painéis do escritório e do
cliente.

A tela organiza empregador, período, programa de tratamento declarado, horários contratuais,
REPs, vínculos, marcações, ausências e movimentos de banco de horas. CNPJ/CPF, registros dos REPs
e matrículas do eSocial permanecem mascarados. Para arquivos extensos, cada tabela mostra no
máximo 200 linhas e orienta o download do original para conferência completa.

As marcações indicam a fonte declarada: original do REP, incluída manualmente, pré-assinalada,
ponto por exceção ou outra fonte. Inclusões, desconsiderações, pré-assinalações e marcações por
exceção aparecem como itens sensíveis para conferência humana; isso não significa que estejam
automaticamente erradas.

A análise confere campos, versão, terminação CRLF, contagens do trailer e referências entre
vínculos, horários, REPs e eventos. **Compatível** significa apenas que essas verificações
técnicas passaram. O sistema não valida o arquivo P7S, não calcula jornada, hora extra, adicional
noturno ou folha, não altera marcações e não conclui regularidade trabalhista.

## Visualizar um extrato OFX

Use `samples/business-files/sample-bank-1.0.2.ofx` para conta bancária ou
`samples/business-files/sample-card-2.0.3.ofx` para cartão. As duas amostras contêm somente dados
fictícios. O sistema reconhece OFX 1.x em SGML e OFX 2.x em XML pelo conteúdo do arquivo.

A tela organiza versão, moeda, período, conta mascarada, saldos declarados e lançamentos. Cada
lançamento mostra data, tipo, descrição, valor e identificadores mascarados. Para arquivos
extensos, aparecem no máximo 200 lançamentos; o original continua disponível para conferência.

Os totais de crédito e débito são apenas somas informativas dos valores declarados no arquivo.
O resultado **FITID sem repetição** indica somente que o mesmo identificador não se repetiu dentro
do extrato analisado. A tela não confirma o saldo no banco, não faz conciliação contábil, não
classifica contas e não substitui o extrato oficial da instituição financeira.

## Visualizar um arquivo CNAB 240

Use `samples/business-files/sample-cnab240-remessa.rem` ou
`samples/business-files/sample-cnab240-retorno.ret`. As amostras são exclusivamente fictícias. O
sistema reconhece o padrão pelo cabeçalho e por registros com 240 posições, independentemente da
extensão `.rem` ou `.ret`.

A tela mostra o fluxo declarado, versão do leiaute, geração, empresa, conta mascarada, lotes e os
campos estruturais comuns dos registros de detalhe. A inspeção confere cabeçalho e trailer do
arquivo, abertura e encerramento dos lotes, sequência dos detalhes e quantidades declaradas. A
tabela visual apresenta no máximo 200 detalhes; o arquivo original permanece disponível.

Quando o retorno de cobrança contém os segmentos obrigatórios `T/U`, a tela também organiza
movimento, documento e nosso número mascarados, vencimento, valor nominal, valor pago, valor
líquido e datas de ocorrência e crédito declaradas. O pagador aparece apenas na visualização
autorizada, com sua inscrição mascarada. Segmento `T` sem `U`, `U` sem `T`, movimento divergente e
valor numérico inválido geram problema estrutural.

Na remessa de cobrança, os segmentos `P/Q` são organizados em uma tabela de títulos com movimento,
documento e nosso número mascarados, vencimento, valor nominal, pagador e cidade/UF. Para entrada de
títulos (`01`), o segmento `Q` é obrigatório; em instruções e alterações ele pode ser opcional. A
inscrição do pagador permanece mascarada e os dados completos não entram na pesquisa global.

O resultado **Estrutura compatível** não significa que o banco aceitou, processou ou liquidou a
remessa. Esta versão não transmite arquivos, não confirma valores ou favorecidos, não concilia
automaticamente, não aplica regras particulares de cada banco e não substitui o retorno nem a conferência no canal
oficial da instituição.

## Imprimir ou salvar a visualização em PDF

Todo arquivo que oferece a ação **Visualizar** também apresenta **Imprimir / salvar em PDF** nos
painéis do escritório e do cliente. O comando abre a janela de impressão do navegador. Escolha uma
impressora física ou o destino **Salvar como PDF**, conforme as opções do seu navegador e sistema
operacional.

O modo de impressão remove menus e botões e reorganiza os cartões da tela em blocos tabulares
compactos. Uma NFS-e comum deve caber em uma página A4; documentos com tabelas extensas, como uma
NF-e com muitos produtos, podem usar páginas adicionais para preservar a legibilidade. Cabeçalhos,
rodapés, endereço da página e numeração são opções do próprio navegador e podem ser ativados ou
desativados na janela de impressão.

O PDF conserva os mesmos campos mascarados apresentados na tela. Ele é criado localmente pelo
navegador, não é armazenado pelo sistema e não substitui XML, NF-e, NFC-e, DANFE, evento fiscal,
NFS-e ou DANFS-e oficial. Para conferência técnica, continue usando **Baixar original**.

Na NF-e, a impressão usa seções horizontais compactas e tabela de produtos em largura total,
aproximando a leitura cotidiana do DANFE. Quando houver muitos produtos, o navegador pode gerar
mais de uma página. A chave e os demais identificadores continuam mascarados; portanto, a saída não
é DANFE e não deve acompanhar mercadoria nem ser usada para comprovar autorização fiscal.

## Limites atuais

- o adaptador genérico confirma apenas a estrutura XML;
- NF-e/NFC-e 4.00 possui validação XSD estrutural local, mas não regras fiscais completas,
  validação criptográfica da assinatura ou consulta de autorização;
- NFS-e nacional 1.01 possui validação XSD estrutural local, mas não validação criptográfica da
  assinatura, regras fiscais completas ou consulta ao Ambiente de Dados Nacional;
- CT-e modelo 57 no leiaute 4.00 possui validação XSD geral local, mas não validação específica do
  modal, assinatura criptográfica, regras fiscais completas ou consulta à SEFAZ;
- MDF-e modelo 58 no leiaute 3.00 possui validação XSD geral local, mas não validação específica do
  modal, assinatura criptográfica, regras fiscais completas, encerramento ou consulta à SEFAZ;
- AFD possui leitura inicial somente do leiaute 004; a assinatura CAdES/P7S e a apuração da
  jornada permanecem fora desta versão;
- AEJ possui leitura inicial somente do leiaute 002; assinatura CAdES/P7S, cálculo de jornada,
  horas extras, adicional noturno e folha permanecem fora desta versão;
- OFX possui leitura inicial de extratos bancários e de cartão em SGML ou XML; investimentos,
  empréstimos, pagamentos, conexão bancária e conciliação automática permanecem fora desta versão;
- CNAB 240 possui inspeção dos campos comuns, pares P/Q de remessa e T/U de retorno de cobrança;
  outros segmentos de produto, regras particulares dos bancos, transmissão e confirmação de
  aceite ou liquidação permanecem fora;
- somente eventos e NF-e/NFC-e que declaram a mesma chave podem ser vinculados automaticamente;
- NFS-e municipal fora do padrão nacional ainda recebe somente análise XML genérica;
- não consulta SEFAZ;
- não altera XML assinado;
- não corrige arquivos automaticamente;
- versões de documentos continuam limitadas a PDF, PNG e JPEG;
- o processamento em lote usa uma fila durável no PostgreSQL e coordenação entre instâncias para
  impedir que o mesmo arquivo seja analisado simultaneamente por dois servidores.

Arquivos reais de clientes não devem ser usados até a revisão de segurança e o ambiente de piloto.


