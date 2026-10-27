# ADR 0006 — Agregado de solicitações e histórico de atores

**Data:** 18 de outubro de 2026  
**Status:** aceita

## Contexto

A v0.2 precisa permitir que contatos externos abram demandas e que a equipe as organize sem
carregar uma coleção operacional crescente junto do cadastro do cliente. O histórico também precisa
identificar contatos externos, enquanto a auditoria existente referencia obrigatoriamente um membro
interno da equipe.

## Decisão

- modelar `ServiceRequest` como agregado separado de `Client`;
- armazenar sempre `OfficeId`, `ClientId` e o contato criador;
- aceitar tipo, prioridade, título e descrição na abertura;
- controlar no domínio estado, prazo, responsável, encerramento e transições permitidas;
- registrar abertura e triagem em `ServiceRequestActivity` acrescentável;
- identificar cada atividade por `ActorKind` e `ActorId`, sem FK polimórfica;
- derivar o escopo externo das claims e revalidar o contato ativo;
- exigir a autorização interna do cliente antes de listar ou triar;
- deixar comentários, anexos e aprovações para incrementos próprios.

## Consequências

O cadastro do cliente permanece pequeno e a solicitação pode evoluir sem criar um agregado único
excessivamente amplo. O histórico comporta atores internos e externos, mas a integridade da origem
do ator é garantida pelo caso de uso, não por uma FK polimórfica. O campo de descrição ainda não é
um canal autorizado para dados reais ou anexos.

