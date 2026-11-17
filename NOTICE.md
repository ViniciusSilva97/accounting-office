# Aviso de uso restrito

O Accounting Office é software proprietário destinado exclusivamente ao uso interno da entidade
contábil parceira autorizada.

- não é software livre nem de código aberto;
- não pode ser vendido, sublicenciado, publicado ou redistribuído;
- o acesso ao repositório não concede direito de reutilização;
- componentes de terceiros permanecem sujeitos às respectivas licenças;
- o software não substitui validação profissional nem sistemas oficiais;
- o uso está sujeito ao arquivo [`LICENSE`](LICENSE) e ao contrato específico entre as partes.

O texto da licença é uma minuta e deverá passar por revisão jurídica antes da implantação
definitiva.

## Validador de mídia

A imagem Docker utiliza os executáveis FFmpeg e ffprobe do pacote da distribuição para
inspecionar e decodificar gravações privadas, em processos separados. Não há biblioteca
FFmpeg vinculada por NuGet ao código proprietário. A licença desses executáveis e de
suas dependências varia conforme o build; builds com componentes GPL não são LGPL puros.
Os avisos originais em /usr/share/doc são preservados. Versões, flags e copyright do
pacote efetivamente instalado ficam em /usr/share/accounting-office/media na imagem.
O projeto não reivindica propriedade desses componentes nem altera suas licenças.
Qualquer distribuição futura de imagens/binários exige revisar as obrigações das versões
efetivas e fornecer os avisos/fontes aplicáveis. A restrição interna do produto permanece.
Referência: https://ffmpeg.org/legal.html.

