# ADR 0013 — Adaptadores versionados para arquivos empresariais

**Estado:** aceita  
**Data:** 20 de outubro de 2026

## Contexto

O escritório precisa receber e analisar formatos com ciclos de vida independentes, como XML de
NF-e, arquivos de ponto, obrigações do SPED, OFX e CNAB. Esses leiautes mudam por versão, órgão,
banco e finalidade. Concentrar todas as regras em um único serviço criaria acoplamento e tornaria
resultados antigos difíceis de reproduzir.

## Decisão

A Central de Arquivos e Validações usará um motor comum e adaptadores versionados que implementam
`IBusinessFileHandler`. O motor preserva o original, controla estados, auditoria e isolamento. Cada
adaptador decide se reconhece o conteúdo, detecta o leiaute, extrai metadados e produz achados
estruturados.

Extensão e MIME são apenas sinais. A detecção deve considerar conteúdo, namespace, raiz, versão ou
assinaturas próprias do formato. Toda análise registra nome e versão do adaptador.

O original é imutável e identificado por SHA-256. Correções e relatórios são artefatos derivados,
vinculados à análise que os produziu. XML assinado nunca é sobrescrito.

## Consequências

- novos formatos entram sem modificar o núcleo;
- resultados podem ser explicados e reproduzidos pela versão do adaptador;
- arquivos desconhecidos produzem estado explícito em vez de erro genérico;
- dois adaptadores com a mesma prioridade não podem reivindicar o mesmo arquivo;
- processamento em lote poderá isolar falhas por item;
- schemas e leiautes oficiais devem ser versionados localmente;
- adaptadores não podem buscar schemas nem outros recursos na rede durante a análise;
- IA poderá explicar achados no futuro, mas não decidirá autonomamente a correção fiscal.

