# Catálogo versionado de modelos fiscais

Entrega da [#189](https://github.com/ViniciusSilva97/accounting-office/issues/189), primeira
fatia da [v0.3/#181](https://github.com/ViniciusSilva97/accounting-office/issues/181).
Decisão técnica: [ADR 0026](decisions/0026-fiscal-template-catalog.md).

## O que esta entrega permite

Administradores ativos organizam modelos por serviço e perfil definidos pelo escritório.
Cada publicação registra uma revisão imutável com nome, três títulos, competência inicial,
autor e data. Serviço/perfil são classificações operacionais; não representam enquadramento
tributário automático nem regras legais. Outro serviço/perfil exige outro modelo.

O catálogo pode ser selecionado ao iniciar ou gerar competências, com revisão resolvida para
o mês consultado e conferida antes da confirmação. O padrão do escritório continua disponível;
rotinas abertas preservam títulos, origem e progresso. [Guia da seleção](fiscal-model-selection.md).

## Como usar

1. Entre como administrador e abra **Carteira fiscal → Catálogo de modelos → Novo modelo**.
2. Informe nome, serviço, perfil, competência inicial e os três títulos. Use **Conferir prévia**.
3. Confira o conteúdo e a competência. **Confirmar publicação** grava a revisão; **Voltar à
   edição** permite ajustar os campos sem publicar.
4. Abra o modelo no catálogo para consultar revisões e preparar a seguinte. O início da nova
   revisão precisa ser posterior ao início da última publicada; serviço e perfil são conservados.

A lista apresenta a revisão mais recente publicada de cada modelo, inclusive com início futuro.
Ela não afirma que essa revisão já está vigente hoje. A seleção por competência usa a revisão
de maior início que não ultrapasse aquele mês. Publicar não altera competências existentes.

Listagem e histórico possuem páginas de 20 itens. Datas de autoria no histórico usam o fuso
do escritório; a competência é um mês de calendário, sem conversão de fuso.

## Concorrência e permissões

Somente administradores ativos consultam/publicam o catálogo. Analistas e clientes não ganham
acesso nesta entrega. Cada escritório consulta seus próprios modelos.

Se outra publicação ocorrer após abrir a edição, a confirmação recebe conflito e não grava.
Reabra o modelo, confira o conteúdo atual e faça outra prévia. Repetir o mesmo POST também
não acrescenta outra revisão. Não há exclusão ou reescrita das revisões publicadas.

## Roteiro de homologação com dados fictícios

- Crie um modelo com início em janeiro/2027; confira a prévia e volte à edição. Verifique que
  ele ainda não aparece no catálogo. Publique e confira a revisão 1 e sua autoria.
- Publique a revisão 2 com início em fevereiro/2027 e títulos diferentes. Confira as duas
  revisões e confirme que uma competência previamente aberta manteve títulos e progresso.
- Abra duas abas na mesma revisão; publique em uma. Na outra, confirme uma edição antiga:
  deve aparecer conflito e a revisão publicada deve permanecer intacta.
- Tente início igual/anterior, campos vazios e acesso com analista. Nenhuma dessas tentativas
  deve publicar. Outro escritório não pode consultar o modelo pelo identificador.
- Gere/inicie uma competência escolhendo o padrão e confirme sua origem; repita escolhendo um
  modelo do catálogo e confira a revisão/títulos na prévia. Rotinas anteriores devem permanecer iguais.

## Implantação e recuperação

Docker continua com os comandos habituais. A migration aditiva
`20261118000300_AddFiscalTemplateCatalog` cria somente `fiscal_template_revisions` e índices;
não preenche nem modifica rotinas anteriores. Faça a cópia operacional antes da atualização.

Down remove a tabela apenas quando vazia. Após publicar revisões, a reversão do esquema é
bloqueada para preservar história; usar correção aditiva ou restauração controlada da cópia,
avaliando os demais dados da instalação. A cópia PostgreSQL existente inclui o catálogo.

## Verificações técnicas

Testes de domínio: identidade, títulos, classificação, autoria e vigência crescente.
Integração: prévia sem escrita, confirmação, conflito concorrente em contextos independentes,
autorização, isolamento, paginação, imutabilidade nos dois SaveChanges, migration vazia/reaplicada
e recusa de Down com dados. As competências anteriores e o fluxo padrão são exercitados.
CI continua exigindo cobertura global >=85%, guard async e testes Docker/recuperação.
