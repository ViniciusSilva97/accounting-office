# Captura e envio de gravação no ambiente local

A captura inicial depende da aba do responsável no Chrome/Edge desktop. Os participantes
podem continuar no celular. O envio recebe um comprovante e é
processado/validado em segundo plano no servidor. Ainda não há histórico, reprodução ou download.

## Atualizar

Na pasta habitual do projeto, mantendo o mesmo projeto Compose e os volumes:

```powershell
git pull --ff-only
docker compose -f compose.yaml -f compose.https.lan.yaml up -d --build
```

Abra https://192.168.3.4:8443 sem alerta. Não reinstale a CA existente e não use down -v.
O perfil local habilita Recordings.Enabled; para desativar só gravação, use
LAN_RECORDING_ENABLED=false no .env e execute up novamente. O perfil público/base mantém
a gravação desligada; ativação é recusada fora de Development/LocalTesting.

## Roteiro

1. Solicite/confirme o horário, admita o solicitante e, se houver, admita cada convidado
   após seu aceite. Use contas distintas.
2. Abra Preparação da gravação. O responsável solicita **um novo pedido da política v2**.
   Cada participante admitido, inclusive o responsável, lê e confirma por si. Confirmações
   da preparação anterior (v1) não são reaproveitadas.
3. Volte à sala. Todos os confirmados devem entrar na chamada e aguardar áudio/vídeo
   conectados. Quem entra só com áudio também pode participar.
4. No computador do responsável, clique **Iniciar gravação**. Confira o aviso de gravação
   nas outras contas. Mantenha a aba aberta e ativa; use fones.
5. Teste falar nos dois lados, silenciar, câmera e compartilhar tela quando suportado.
   Com quatro participantes, confira qualidade/legibilidade e consumo do computador.
6. Clique **Parar e concluir envio** e aguarde a mensagem de envio privado concluído,
   aguardando validação. A conversa e a chamada devem continuar.
7. Teste saída de participante, retirada de confirmação, perda de conexão e fechamento
   da aba. Esses casos interrompem a captura e não publicam arquivo como concluído.
   Para testar novamente, revalide os participantes e, quando necessário, peça novas
   confirmações. Sair/reentrar na chamada muda a presença e interrompe o segmento atual.
8. Ao encerrar pelo formulário ou sair da chamada pelo botão, o gravador tenta parar
   e enviar o último bloco antes da ação. Navegar/fechar/atualizar a página não pode
   aguardar esse envio e pode resultar em gravação interrompida.

O gravador para automaticamente cinco segundos antes do fim previsto. Seal abre só
vinte segundos para finalizar o envio já autorizado, inclusive após encerramento normal.
Não estende captura, não permite novo segmento e não ignora revogação de segurança.

## Armazenamento e limites

- Blocos em volume accounting_recordings, fora de wwwroot e do armazenamento de documentos.
- Backend: streaming com buffer de 64 KiB; bloco máximo de 2 MiB. Cliente corta em 1 MiB.
- Fila local máxima de 8 MiB; três tentativas por bloco, preservando sequência/hash.
- Limites iniciais: 256 MiB por gravação, 1 GiB reservado por escritório, dez segmentos
  por atendimento. Contam também os dados interrompidos e pendentes. Não há exclusão
  automática nem ferramenta de retenção nesta entrega; atingir quota bloqueia nova
  gravação e preserva o atendimento sem gravação.
- scripts/compose-backup.sh inclui blocos, metadados, documentos e chaves no fluxo
  existente. Parar o web para copiar interrompe gravações em curso; planeje a janela.

Complete verifica os recibos, sequência, manifesto, tamanho, hash e cabeçalho. Esses
controles **não comprovam decodificação completa do WebM**. Por isso o estado é
AwaitingValidation e nenhum endpoint publica, reproduz ou permite baixar a mídia.
O worker persistente agora monta e valida o container por decodificação; o resultado
interno Ready é separado do recibo. Histórico, permissões atuais de reprodução/download
e retenção ficam na #173. Consulte [finalização](recording-finalization.md) para flags,
quota adicional por tentativa, retomada e limites de operação.

## Homologação pendente

A suíte automatizada usa o compositor de produção e mídia sintética no Chrome, inclusive
fluxos nativos de quatro contextos. Backend valida streaming, CSRF, propriedade,
revogação, expiração, último bloco, hashes e recibos separadamente. Não comprova uma
reunião longa em aparelhos físicos nem conectividade entre redes.

Registre modelos/navegadores, CPU, memória, aquecimento, upload, qualidade do áudio e
legibilidade da tela. Não habilite em produção ou múltiplas instâncias com base apenas
nos testes locais.
