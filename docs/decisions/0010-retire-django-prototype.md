# ADR 0010 — Retirada do protótipo Django

## Status

Aceita em 18 de outubro de 2026.

## Contexto

A matriz `docs/equivalence-v0.1.md` aprovou a equivalência do primeiro fluxo vertical em .NET. Os
incrementos posteriores de contatos, identidade externa, MFA, solicitações, recuperação de senha e
documentos foram desenvolvidos somente na nova plataforma e validados por testes automatizados e
execução manual no Docker.

Manter duas implementações no projeto ativo aumentava ruído, tempo de CI e risco de uma mudança ser
feita na plataforma errada. Ao mesmo tempo, a referência antiga ainda pode ajudar em auditorias da
migração.

## Decisão

Remover da árvore ativa o código Django, suas migrações, templates, arquivos estáticos, testes,
dependências Python e job legado de CI. A compilação, os testes, a cobertura e a imagem passam a
usar somente ferramentas .NET e Docker.

Preservar o último commit que contém as duas plataformas na branch
`archive/django-v0.1-final`. O histórico Git e `docs/equivalence-v0.1.md` permanecem como evidência
da migração.

## Consequências

- `main` passa a apresentar somente a implementação .NET ativa;
- correções e módulos novos não possuem caminho Django;
- a CI fica menor e deixa de instalar Python, Django e `uv`;
- a consolidação de cobertura passa a ser executada por `tools/AccountingOffice.Coverage`;
- uma consulta ou restauração do protótipo exige usar a branch de arquivo ou o histórico Git;
- a remoção não altera os portões de segurança exigidos antes de dados reais e do piloto.

