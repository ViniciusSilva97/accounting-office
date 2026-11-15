# Perfil opcional para homologar o vídeo

Este perfil prepara HTTPS e TURN em um servidor com IPv4 público. Ele não contrata servidor,
configura DNS ou inicia serviços sozinho. Não há domínio/IP definidos para o escritório nesta entrega.
Use uma instância do aplicativo e o mesmo nome de projeto Compose da instalação existente.

## Requisitos

- Servidor Linux com Docker Engine e Compose 2.24.4 ou mais recente; Python 3.10+ para as ferramentas.
  Prepare o arquivo em sistema de arquivos com permissões POSIX, não em pasta Windows compartilhada.
- Dois nomes DNS, por exemplo conecta.seudominio.com e turn.seudominio.com, com registros A
  diretos para o IPv4 público do servidor, sem proxy/CDN ou registro AAAA neste perfil IPv4.
- Portas públicas TCP 80/443 para HTTPS, UDP/TCP 3478 para TURN e UDP 49160–49259 para relay.
  Em NAT, o IP público precisa encaminhar essas portas ao mesmo servidor preservando os números.
- Configuração base .env já preparada, com senha do PostgreSQL e chave Meilisearch reais.
  O gerador não copia, modifica ou inventa essas credenciais.

O perfil usa Caddy 2.11.9-alpine e coturn 4.19.0-r0 com versões fixadas e testadas no CI.
HTTPS é automático no domínio web quando o serviço é iniciado e a validação pública do domínio funciona.
Este TURN inicial atende UDP/TCP em 3478. Ele não fornece turns/TLS em 5349; redes que bloqueiem
3478 podem exigir um serviço TURN TLS separado, suportado pela configuração de mídia existente.
O conteúdo da mídia WebRTC permanece cifrado durante o relay.

## Preparar o arquivo protegido

No checkout do projeto no servidor, substitua os nomes e o IP por dados reais:

```bash
python3 scripts/video_environment.py prepare \
  --web-host conecta.seudominio.com \
  --turn-host turn.seudominio.com \
  --public-ip IPV4_PUBLICO_DO_SERVIDOR
```

O comando cria .env.video com permissão 600, segredo aleatório e vídeo desativado. Não sobrescreve
um arquivo existente e não imprime o segredo. Não publique o conteúdo nem execute source nesse arquivo.
Se a faixa privada 172.30.43.0/24 conflitar com sua rede, prepare o arquivo com --proxy-subnet e
--proxy-ip apropriados. O IP do proxy precisa deixar o gateway e outros endereços para os containers.

```bash
python3 scripts/video_environment.py check
python3 scripts/video_environment.py check --compose --project-name NOME_DO_PROJETO_EXISTENTE
```

O primeiro comando só valida o arquivo. --compose valida a configuração efetiva sem iniciar
containers e sem imprimir o JSON com segredos. Também recusa diferenças causadas por variáveis
exportadas, incluindo ativação acidental do vídeo. Use --base-env se a configuração base estiver
em outro arquivo. A seleção explícita de projeto preserva os nomes dos volumes e dos serviços
da instalação existente; não use um nome novo por engano.

## Iniciar o perfil quando servidor e DNS estiverem prontos

Execute os comandos de implantação com o mesmo projeto e arquivos que foram validados:

```bash
docker compose --project-name NOME_DO_PROJETO_EXISTENTE \
  --env-file .env --env-file .env.video \
  -f compose.yaml -f compose.video.yaml up -d --build --wait
```

O overlay remove a publicação direta da porta do aplicativo; o acesso passa pelo Caddy em HTTPS.
O aplicativo reconhece X-Forwarded-For/Proto apenas do IP exato do proxy. Cookies passam a receber
Secure em requisições HTTPS encaminhadas. Host público é limitado ao domínio configurado, e o
healthcheck usa esse Host explicitamente. Não habilite a opção global de confiar em qualquer proxy.

TURN usa segredo no ambiente e arquivo temporário 600 dentro do container sem raiz gravável.
CLI/admin não são ativados. O perfil limita a faixa de relay e quotas e bloqueia destinos privados,
loopback e multicast. Meça consumo de banda/capacidade no ambiente real. O perfil não suporta CDN,
IPv6 ou múltiplas réplicas sem adaptação e nova validação.

## Diagnosticar antes de habilitar a chamada

```bash
python3 scripts/video_environment.py check --compose \
  --project-name NOME_DO_PROJETO_EXISTENTE --network
```

--network faz consultas DNS, verifica certificado HTTPS/prontidão e exige resposta 401 na
sinalização anônima. Depois autentica no TURN com credencial de um minuto, aloca relay IPv4,
verifica integridade/IP anunciado e solicita liberação. Não entra em salas nem envia áudio/vídeo.
O teste não comprova tráfego nas portas de relay, TURN via TCP ou chamada entre redes diferentes.
Em servidores atrás de NAT sem hairpin, o teste pelo próprio IP público pode falhar; use uma máquina
administrativa confiável em outra rede, mantendo o arquivo de configuração protegido. Nunca envie
o segredo ao cliente para executar o diagnóstico.

Após preparar o ambiente de homologação, altere apenas APPOINTMENT_VIDEO_ENABLED para true no
arquivo protegido, repita --compose e recrie web com os mesmos argumentos de projeto/arquivos.
Isso habilita o botão no ambiente escolhido; ainda é necessário cumprir o roteiro de duas contas,
redes e dispositivos em [ativação e homologação](appointment-video-installation.md). A entrega de
código e os testes de infraestrutura do CI não representam homologação de câmera/áudio reais.

## Voltar e preservar configurações

Para desativar chamadas, retorne APPOINTMENT_VIDEO_ENABLED=false, valide e recrie web usando o
mesmo perfil. Mantenha o proxy ativo para continuar o acesso HTTPS. Não use down -v para mudar
configuração: isso removeria volumes do projeto. Retirar o overlay exige revisar explicitamente
portas e rota de acesso, pois o Compose base publica a porta HTTP do aplicativo.

As cópias existentes de banco/documentos/chaves continuam independentes. Elas não incluem
.env.video nem os volumes video_caddy_data/video_caddy_config. Preserve o arquivo protegido no
armazenamento de segredos do servidor e inclua o estado do Caddy na política operacional apropriada.
Não publique arquivos de configuração ou a saída integral de docker compose config em chamados.

Referências: [merge Compose](https://docs.docker.com/reference/compose-file/merge/),
[proxy ASP.NET Core](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0),
[Caddy reverse_proxy](https://caddyserver.com/docs/caddyfile/directives/reverse_proxy),
[coturn Docker](https://github.com/coturn/coturn/blob/docker/4.19.0-r0/docker/coturn/README.md).
