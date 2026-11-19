# Seleção do modelo fiscal por competência

Entrega da [#191](https://github.com/ViniciusSilva97/accounting-office/issues/191), segunda
fatia da [v0.3/#181](https://github.com/ViniciusSilva97/accounting-office/issues/181).
Complementa o [catálogo](fiscal-template-catalog.md) e o [ADR 0027](decisions/0027-fiscal-model-selection.md).

## Escolher e conferir

Equipe ativa com permissão de alteração do cliente pode selecionar um modelo sem receber
permissão para publicar modelos no catálogo. Administradores continuam responsáveis pela publicação.
Serviço/perfil são rótulos operacionais: não classificam automaticamente a empresa ou suas obrigações.

Na rotina de uma competência ainda não iniciada:

1. Confira a competência e pesquise pelo nome, serviço ou perfil do modelo.
2. Escolha **Padrão do escritório** ou um modelo e use **Conferir modelo**.
3. Confira nome, revisão, início de vigência e os três títulos antes de **Iniciar rotina fiscal**.

Na **Carteira fiscal → Gerar rotinas por competência**, confira competência e modelo, selecione
os clientes e confirme a geração. O mesmo modelo conferido será usado nas novas rotinas do lote.
Clientes já iniciados conservam sua própria origem, mesmo que ela seja diferente da seleção atual.
Depois, planeje prazo, responsável e revisor em cada rotina.

São mostrados até 50 resultados por pesquisa, além do modelo selecionado. Refine a pesquisa quando
houver mais modelos. Não aparecem modelos de outro escritório ou sem revisão válida para o mês.

## Vigência e preservação

Para o catálogo, a revisão usada é a última com início até a competência escolhida. Uma revisão
publicada para abril não substitui a de janeiro ao abrir março. O padrão do escritório, por sua
vez, usa a revisão atual conferida na prévia, sem atribuir uma vigência histórica que não possui.

A confirmação revalida a revisão mostrada. Se ela ficou desatualizada, nada é criado e a página
mostra uma nova prévia com aviso. Confira novamente antes de confirmar. Uma publicação futura
que não altera a revisão aplicável àquele mês não invalida a seleção.

A rotina preserva os títulos e o identificador da origem na abertura. A tela e o histórico
mostram a revisão original; etapas do histórico usam os títulos da própria rotina. Alterações
posteriores no catálogo ou no padrão não mudam competências abertas.

Repetir ou executar abertura/geração em paralelo não duplica competências. Se todas já existem,
a operação não reaplica o modelo; se houver novas, a seleção atual é validada antes de criá-las.
Clientes sem autorização ou seleção inválida impedem a criação do lote inteiro.

## Teste dirigido com dados fictícios

- Publique um modelo com início em janeiro/2027 e outra revisão para abril/2027. Com um membro
  autorizado, confira março e abril: as prévias devem mostrar as revisões correspondentes.
- Abra março, avance uma etapa e publique outra revisão. Confira origem, títulos, progresso e
  histórico de março: devem permanecer iguais.
- Abra a prévia de um mês futuro. Em outra aba, publique revisão que altere o modelo daquele mês.
  Confirme a prévia antiga: deve aparecer aviso, sem criação; confira a nova prévia e confirme.
- Repita com alteração do padrão do escritório entre a prévia e a confirmação.
- Gere um lote e repita a operação; confirme que as rotinas existentes não mudaram. Tente acesso
  sem carteira ou por outro escritório: não deve haver criação ou exposição de modelos alheios.

## Implantação, banco e compatibilidade

Docker mantém os comandos habituais, sem novo serviço, dependência ou configuração. Faça a cópia
operacional antes de atualizar. A migration aditiva `20261118000400_AddFiscalRoutineTemplateOrigin`
acrescenta origem opcional, chave composta de escritório e restrição de origem única. Não preenche
origem retroativa nem muda dados das competências existentes. O backup PostgreSQL inclui o campo.

Down é permitido se nenhuma rotina usa o catálogo. Após uso, a reversão é recusada para não apagar
a origem; usar correção aditiva ou recuperação controlada da cópia. A proteção de imutabilidade
da aplicação alcança origem e títulos nos SaveChanges síncrono e assíncrono. SQL administrativo
continua sujeito a controles próprios; não é oferecida uma trigger de imutabilidade.

As assinaturas anteriores de abertura/geração continuam usando o padrão do escritório para
compatibilidade. A interface envia a seleção explícita com os IDs conferidos. Esses IDs detectam
prévia desatualizada; não substituem autorização. O servidor revalida cliente, escritório e origem.

## Continuidade

Catálogo e seleção/origem estão implementados. A v0.3 ainda exige recorrência supervisionada,
calendário/dependências/SLA, indicadores e homologação dirigida. Sem motor fiscal próprio ou
mudança na quantidade/ordem das três etapas V1.
