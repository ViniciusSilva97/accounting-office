# Contexto de IA — arquivos empresariais

## Estado após as PRs #22 e #24

A fundação relacional, a migration, o armazenamento local e os casos de uso estão implementados.
A PR #24 introduziu `UnifiedFileIntakeHandler`, um único formulário em cada painel e uma linha do
tempo visual combinada. Os agregados `ClientDocument` e `BusinessFile` continuam separados.
A issue #25 adicionou `NFeXmlBusinessFileHandler` para NF-e/NFC-e 4.00. A issue #40 evolui o
adaptador para 1.1.0 e adiciona validação XSD oficial local.
A issue #42 evolui o adaptador para 1.2.0 e concentra a seleção de pacotes no
`BusinessFileSchemaCatalog`.
A issue #34 acrescenta `NFeEventXmlBusinessFileHandler` 1.0.0 para eventos 1.00, começando pelo
cancelamento `110111`.
A issue #36 acrescenta `NationalNfseXmlBusinessFileHandler` 1.0.0 para a NFS-e de padrão
nacional, com leitura dos leiautes 1.00 e 1.01.
A issue #46 leva esse adaptador à versão 1.1.0 e valida o leiaute 1.01 com o pacote local
`NFSe-ESQUEMAS_XSD-v1.01-20260209`.
A issue #48 adiciona referências fiscais normalizadas e liga eventos à NF-e/NFC-e correspondente.
A issue #50 adiciona `CTeXmlBusinessFileHandler` e visualização semântica para CT-e modelo 57.
A issue #52 adiciona `MDFeXmlBusinessFileHandler` e visualização semântica para MDF-e modelo 58.
A issue #54 inicia o bloco de ponto e folha com `Afd004BusinessFileHandler` e visualização do AFD.
A issue #56 acrescenta `Aej002BusinessFileHandler` e visualização somente de leitura do AEJ 002.
A issue #58 inicia o bloco financeiro com `OfxBusinessFileHandler` para extratos SGML e XML.
A issue #60 adiciona `Cnab240BusinessFileHandler` para inspeção comum de remessa e retorno.
A issue #62 evolui o adaptador para 1.1.0 com pares T/U do retorno de cobrança.
A issue #64 evolui o adaptador para 1.2.0 com pares P/Q da remessa de cobrança.

## Invariantes

- original imutável e identificado por SHA-256;
- índice idempotente por escritório, cliente e hash;
- reenvio do mesmo conteúdo retorna o registro original com `WasDuplicate = true`;
- isolamento obrigatório por escritório e cliente;
- portal exige contato ativo do cliente e nunca aceita um ClientId informado pelo navegador;
- autoria diferencia `OfficeMember` e `ClientContact`;
- a fachada decide apenas o destino e nunca replica regras dos agregados;
- PDF/imagem enviado diretamente pelo escritório é concluído e entregue ao cliente;
- a linha do tempo unificada é um modelo de apresentação, não um novo agregado;
- análise registra nome e versão do adaptador;
- ausência de adaptador é estado `Unsupported`;
- falha usa mensagem sanitizada, sem conteúdo integral;
- correção gera artefato derivado;
- XML assinado nunca é sobrescrito;
- DTD e entidades externas são proibidos;
- nenhum schema é baixado durante o processamento;
- NF-e/NFC-e 4.00 usa os XSDs incorporados do pacote oficial `PL_010f_v1.04`;
- o catálogo seleciona por tipo de documento + leiaute e permite somente um pacote ativo por chave;
- pacotes legados permanecem registrados; nunca sobrescrever a pasta de um pacote anterior;
- o resolvedor XSD aceita somente os cinco recursos locais versionados e nunca acessa rede;
- em `nfeProc`, somente o elemento filho `NFe` é validado pelo XSD disponível;
- XSD confirma compatibilidade estrutural, não assinatura criptográfica, autorização, regras
  fiscais ou situação atual na SEFAZ;
- falhas XSD persistem contagem e primeira posição, nunca mensagem bruta ou trecho do XML;
- o adaptador NF-e/NFC-e tem prioridade maior que o XML genérico e não confia na extensão;
- chave, CNPJ/CPF e protocolo aparecem mascarados nos achados;
- a interface traduz códigos de achados, mas a persistência e as APIs mantêm códigos estáveis;
- horários da UI usam `Office.Timezone`, nunca o fuso local do contêiner;
- reanálise é exclusiva da equipe com permissão de alteração e reutiliza o original imutável;
- cada reanálise acrescenta uma execução; resultados anteriores nunca são sobrescritos;
- o portal consulta o histórico, mas não dispara reanálise;
- visualizações são projeções efêmeras construídas depois da autorização de download;
- análise persistida e visualização usam contratos separados;
- nenhum visualizador persiste ou aceita HTML vindo do arquivo;
- NF-e/NFC-e possuem visualização semântica compartilhada pelos dois portais;
- tabelas visuais de produtos são limitadas a 200 linhas;
- eventos de NF-e têm prioridade 110 sobre NF-e e XML genérico;
- o formato detectado do evento pode ser pesquisado, mas justificativa, XML bruto, chave completa
  e protocolos não entram no índice secundário;
- referências fiscais persistem somente esquema, papel e SHA-256; chave completa e hash não saem
  no snapshot nem entram no Meilisearch;
- relações exigem o mesmo escritório, cliente, esquema e hash e funcionam nas duas ordens de envio;
- vínculo semântico entre XMLs não comprova aplicação ou validade do evento na SEFAZ;
- a visualização do evento não transmite nem aplica mudanças à NF-e relacionada;
- NFS-e nacional é reconhecida somente pela raiz `NFSe` e namespace oficial do SPED;
- NFS-e nacional 1.01 usa quatro XSDs incorporados; 1.00 é reconhecida, mas fica sem validação
  enquanto não houver pacote ativo próprio;
- CT-e modelo 57 usa cinco XSDs incorporados do pacote `PL_CTe_400_NT2026.004_RTC_1.00` para a
  validação geral do elemento `CTe`; validação específica do modal permanece separada;
- CT-e OS e eventos de CT-e permanecem fora do adaptador inicial;
- a chave do CT-e é persistida somente como SHA-256 no esquema `CTE_ACCESS_KEY`;
- a visualização de CT-e é efêmera, mascarada, imprimível e não substitui DACTE;
- MDF-e modelo 58 usa quatro XSDs incorporados do pacote `PL_MDFe_300b_NT012025_1.03` para a
  validação geral do elemento `MDFe`; validação específica do modal permanece separada;
- a chave do MDF-e é persistida somente como SHA-256 no esquema `MDFE_ACCESS_KEY`;
- a visualização de MDF-e é efêmera, mascarada, imprimível, não encerra o manifesto e não
  substitui DAMDFE;
- AFD é reconhecido pelo cabeçalho fixo; extensão e MIME não bastam;
- somente o leiaute AFD 004 recebe interpretação; versões anteriores permanecem preservadas como
  não suportadas;
- o parser AFD limita bytes, linhas e comprimento, decodifica ISO-8859-1 e nunca persiste a linha
  bruta em achados;
- CRC-16/KERMIT, ordem do NSR, comprimentos e trailer são conferências técnicas, não conclusão
  trabalhista;
- CPF/CNPJ, equipamento e fabricante aparecem mascarados; marcações visuais são limitadas a 200;
- assinatura CAdES/P7S é apenas reconhecida, nunca declarada válida nesta versão;
- a visualização de AFD não gera AEJ, espelho de ponto, apuração ou correção de marcações;
- AEJ é reconhecido pelo cabeçalho `01` delimitado; extensão e MIME não bastam;
- somente o leiaute AEJ 002 recebe interpretação; versões diferentes permanecem preservadas como
  não suportadas;
- o parser AEJ limita bytes, linhas e comprimento, decodifica ISO-8859-1 e não persiste linhas
  brutas em achados;
- trailer, campos e referências entre REP, vínculo, horário e marcação são conferências técnicas,
  não conclusão trabalhista;
- CPF/CNPJ, registro de REP e matrícula eSocial aparecem mascarados; tabelas visuais são limitadas
  a 200 linhas;
- marcação manual, desconsiderada, pré-assinalada ou por exceção deve ser destacada sem ser
  automaticamente classificada como irregular;
- a visualização de AEJ não valida P7S, não calcula jornada ou folha, não altera marcações e não
  substitui AFD ou espelho de ponto;
- OFX é reconhecido por cabeçalho e corpo, nunca apenas por extensão ou MIME;
- OFX 1.x SGML e 2.x XML são aceitos; XML mantém DTD e entidades externas bloqueados;
- somente extratos bancários e de cartão entram nesta primeira versão;
- tamanho, quantidade de transações e linhas visuais possuem limites explícitos;
- conta, banco, agência, FITID e documento aparecem mascarados;
- descrições e lançamentos ficam na projeção autorizada e não entram no Meilisearch;
- repetição de FITID é divergência técnica, não prova de duplicidade no banco;
- totais, saldos e sinais são dados declarados; a aplicação não concilia nem confirma o extrato;
- CNAB 240 é reconhecido por cabeçalho e registros fixos de 240 posições, não por extensão;
- o parser CNAB limita bytes e registros e confere arquivo, lotes, sequências, trailers e contagens;
- identificadores de empresa, convênio e conta permanecem mascarados;
- transmissão, aceite, liquidação e regras particulares dos bancos não fazem parte desta versão;
- somente os segmentos T/U comuns do retorno de cobrança recebem interpretação financeira inicial;
- T/U são pareados em ordem, valores usam duas casas implícitas e códigos C044 desconhecidos não
  recebem significado presumido;
- documento, nosso número e inscrição do pagador ficam mascarados; nomes e títulos permanecem
  apenas na projeção efêmera autorizada e fora do Meilisearch;
- movimento e valores T/U são declarados pelo arquivo e nunca comprovam liquidação ou crédito;
- segmentos P/Q da remessa são pareados em ordem e devem pertencer ao mesmo lote e movimento;
- Q é obrigatório para entrada de títulos (`01`) e opcional nas instruções/alterações previstas no
  leiaute; Q sem P sempre é problema estrutural;
- valores e vencimentos P são declarados pelo arquivo e não comprovam registro ou aceite bancário;
- inscrição e identificadores P/Q ficam mascarados; nome e localização do pagador existem somente
  na projeção efêmera autorizada e permanecem fora do Meilisearch;
- resultados XSD da NFS-e são sanitizados e usam `NFSE_XSD_VALID`, `NFSE_XSD_INVALID` e
  `NFSE_XSD_WARNING`;
- NFS-e municipal com outro namespace continua no fallback genérico;
- a pesquisa pode receber o formato **NFS-e nacional** e o leiaute, nunca a descrição do serviço,
  o XML bruto ou identificadores completos;
- a visualização da NFS-e nacional não substitui DANFS-e, validação criptográfica da assinatura ou
  consulta ao ADN;
- toda visualização semântica oferece impressão física ou salvamento em PDF pelo navegador;
- a impressão reutiliza a projeção mascarada, não cria artefato no servidor e não substitui
  documento fiscal auxiliar oficial;
- a impressão usa blocos tabulares compactos; NFS-e comum deve ocupar uma página A4, enquanto
  tabelas extensas podem paginar para preservar a legibilidade;
- a saída não pode ser chamada de DANFE ou DANFS-e sem implementar todos os campos, chave, QR Code
  e demais exigências oficiais aplicáveis;
- NF-e usa a variante de impressão `nfe`, com faixas horizontais, quatro colunas de campos e tabela
  de produtos em largura total; NFC-e não deve herdar essa variante porque possui leiaute próprio;
- a issue #68 adiciona lotes somente de arquivos analisáveis, com até 20 itens, 10 MB por item e
  50 MB no total;
- cada item do lote reutiliza autorização, hash e idempotência existentes e é confirmado
  separadamente; uma rejeição não cancela os demais;
- o estado `Queued` no PostgreSQL é a fila durável e sobrevive ao reinício da aplicação;
- o worker usa um escopo por arquivo e continua depois de uma falha; o envio individual permanece
  síncrono;
- um coordenador singleton serializa análises na instância para o worker não disputar itens com
  uploads individuais ou reanálises;
- a issue #72 adiciona um advisory lock PostgreSQL por arquivo ao caminho comum de processamento;
- worker, upload individual e reanálise tentam a mesma trava antes de iniciar uma análise;
- a trava usa conexão dedicada e desaparece com a liberação ou interrupção da conexão, permitindo
  múltiplas instâncias sem tabela, migration ou broker;
- a issue #70 usa `BusinessFileAnalysis` como histórico de tentativas e não cria migration;
- falha ao abrir ou sondar o original cria `BusinessFileSafeReadHandler` com resumo sanitizado e
  estado `Failed`; exceção bruta e caminho físico nunca chegam ao snapshot;
- o dashboard interno lista somente arquivos operacionais de clientes acessíveis ao membro;
- somente o escritório pode usar **Tentar novamente**, por meio do fluxo versionado de reanálise;
- a issue #74 projeta categorias e sinônimos predefinidos por formato na pesquisa; SHA-256,
  mensagens de achados, identificadores, contas, valores e transações ficam fora;
- a issue #76 projeta saúde da fila no dashboard: `Queued` acima de 10 minutos e `Processing` acima
  de 30 minutos geram `Stalled`; falhas sem atraso geram `Attention`;
- saúde da fila é efêmera, autorizada e informativa: não persiste, não altera arquivos, não aciona
  retry e não participa de `/health/ready`;
- IA pode explicar, mas não decidir correções fiscais.

## Próximo trabalho

Validar manualmente as amostras nos dois portais, incluindo MDF-e, AFD, AEJ, OFX e CNAB 240,
impressão e achados.
Depois adicionar métricas externas da fila. Novos formatos devem fornecer
outro `IBusinessFilePreviewBuilder`, sem ramificações nas Razor Pages.


