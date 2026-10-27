# ADR 0002 — .NET como plataforma-base

## Status

Aceita em 14 de outubro de 2026.

Migração concluída em 18 de outubro de 2026; consulte a ADR 0010 para a retirada do protótipo.

## Contexto

O protótipo inicial foi construído com Django para validar rapidamente cadastro, onboarding,
permissões e auditoria. A estratégia de longo prazo passou a exigir uma plataforma comum para os
sistemas do grupo, forte modelagem de domínio, organização modular e reutilização controlada de
componentes.

## Decisão

O Accounting Office será reconstruído em .NET 10 LTS, usando C#, ASP.NET Core, Entity Framework
Core e PostgreSQL.

A aplicação começará como monólito modular. Componentes técnicos comprovadamente reutilizáveis
poderão ser extraídos para pacotes internos e templates de projeto. Regras de negócio permanecerão
no módulo que as possui.

A migração ocorrerá por comportamento: requisitos e testes do protótipo serão preservados, mas não
haverá tradução mecânica de arquivos Python para C#.

## Consequências

- o código Django deixa de receber novos módulos de produto;
- a próxima implementação ocorrerá na branch `migration/dotnet`;
- o primeiro marco deve alcançar equivalência no fluxo de cadastro e onboarding;
- decisões arquiteturais relevantes serão registradas em ADRs;
- o monólito modular será preferido a microsserviços prematuros;
- versões LTS e a política oficial de suporte orientarão upgrades;
- a extração de bibliotecas compartilhadas exigirá uso real em mais de um projeto.

## Relação com decisões anteriores

Esta decisão altera a plataforma, mas preserva a ADR 0001: o produto continua integration-first e
não assume inicialmente motores oficiais de folha, fiscal ou contabilidade.

