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
validade fiscal**: nesta etapa ele confirma a estrutura reconhecida e extrai informações para
conferência humana.

## Reanalisar um arquivo

Quando um adaptador receber melhorias, o escritório pode usar **Reanalisar** no item já armazenado.
O sistema reutiliza o original imutável, executa o adaptador atual e acrescenta uma nova análise. O
resultado anterior não é apagado: escritório e cliente podem abrir **Histórico de análises** para
consultar adaptador, versão, horário e achados de cada execução. O portal do cliente é somente para
consulta e não oferece o comando de reanálise.

## Pesquisar no histórico

Na área do escritório, abra a central de arquivos do cliente e use **Pesquisar arquivos**. É
possível combinar:

- nome original, formato, leiaute ou início do SHA-256;
- estado da análise;
- formato detectado, como `NF-e` ou `NFC-e`;
- data inicial e final do envio.

As datas seguem o fuso configurado do escritório. O resultado informa o total encontrado e usa
páginas para não carregar todo o histórico de uma vez. **Limpar filtros** retorna à listagem
completa. A pesquisa nunca examina o conteúdo do arquivo nem o texto livre dos achados.

Se nenhum item aparecer, confira os filtros e o cliente selecionado. A busca sempre permanece
limitada ao cliente aberto na tela.

## Limites atuais

- o adaptador genérico confirma apenas a estrutura XML;
- NF-e/NFC-e ainda não possui validação XSD nem regras fiscais completas;
- não consulta SEFAZ;
- não altera XML assinado;
- não corrige arquivos automaticamente;
- versões de documentos continuam limitadas a PDF, PNG e JPEG;
- processamento em lote e fila durável serão adicionados em incremento futuro.

Arquivos reais de clientes não devem ser usados até a revisão de segurança e o ambiente de piloto.

