# Análise de arquivos empresariais

A Central de Arquivos e Validações está em desenvolvimento para a v1.0.

Ela permitirá enviar arquivos usados no escritório, identificar o formato e apresentar erros,
avisos e divergências de maneira organizada. O arquivo original será preservado. O sistema não
alterará silenciosamente XML assinado nem substituirá a revisão profissional.

A primeira entrega operacional aceitará XML de NF-e/NFC-e fictício ou sanitizado. Arquivos reais de
clientes não devem ser usados até a conclusão da persistência, autorização, revisão de segurança e
ambiente de piloto.

Resultados previstos:

- formato e versão detectados;
- resumo dos dados principais;
- erros técnicos e localização;
- avisos e divergências;
- relatório derivado para conferência;
- histórico do adaptador que produziu a análise.
