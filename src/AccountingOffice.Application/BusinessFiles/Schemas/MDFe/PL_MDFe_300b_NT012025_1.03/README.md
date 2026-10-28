# Schemas MDF-e 3.00b

Recorte controlado do pacote oficial **PL_MDFe_300b_NT012025_1.03**, publicado pelo Portal do
MDF-e em 10 de outubro de 2025. Os arquivos são recursos incorporados; o processamento nunca
consulta schemas remotos.

Arquivos mantidos para a primeira etapa de validação estrutural do elemento `MDFe`:

- `mdfe_v3.00.xsd`;
- `mdfeTiposBasico_v3.00.xsd`;
- `tiposGeralMDFe_v3.00.xsd`;
- `xmldsig-core-schema_v1.01.xsd`.

Origem oficial:
`https://www.cte.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=0xlG1bdBass%3D`.

Esta fatia valida a estrutura geral do MDF-e. A validação específica do modal permanece separada
e não deve ser presumida pelo resultado geral. O catálogo permite trocar o pacote ativo sem
alterar o adaptador nem apagar versões anteriores.

SHA-256 dos arquivos incorporados:

```text
d65d1326b6ff3b93522fb80a6c2c70692f62b67e5e366855edc5bceddb4aa0d2  mdfeTiposBasico_v3.00.xsd
0af8a6dd60dd2fe799da41d84ebdfac7922e676df2d7395927878a3ef552944e  mdfe_v3.00.xsd
bcf13cb3df70f1daec09b67d552bae62d3808972640c30859371fc74ea83ead8  tiposGeralMDFe_v3.00.xsd
8ce2a385b593c85acf09cb03521f9e730dad2b2e6a5d02cc6f5b688ca94ce230  xmldsig-core-schema_v1.01.xsd
```
