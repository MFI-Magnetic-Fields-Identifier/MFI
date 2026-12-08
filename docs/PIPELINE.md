# MFI — pipeline de identificação, detecção e localização

Este pacote de alterações conecta as quatro operações no fluxo de câmera existente: MobileNetV3 Small para presença, YOLO-World para localizar motores, o classificador MobileNetV3 atual para classificar cada recorte e a visualização conceitual posicionada sobre a caixa detectada.

## O que muda no comportamento

1. `POST /identify` recebe uma foto e executa a identificação em sequência. A primeira etapa retorna `motor`, `non_motor` ou `uncertain`. Um `non_motor` de alta confiança encerra o fluxo; um resultado `uncertain` segue para o YOLO como segunda evidência, sem ser promovido automaticamente a motor confirmado.
2. Para presença positiva ou incerta, YOLO-World recebe prompts de motores elétricos e retorna caixas normalizadas em relação à imagem original. Cada região é recortada com uma pequena margem e enviada ao classificador de tipos já existente. Quando a presença inicial era incerta, a resposta sempre exige confirmação visual mesmo se o tipo do recorte receber pontuação alta.
3. A resposta traz `bounding_box`, confiança do detector, candidatos e estado de confirmação para cada região. `motor_not_located` é diferente de `non_motor`: significa que a presença parece positiva, mas a caixa não foi localizada.
4. O React desenha a caixa e o padrão ilustrativo dentro da região real encontrada. Quando o tipo é `unknown`, mostra somente a caixa, sem atribuir linhas a um tipo arbitrário.

O endpoint antigo `POST /predict` continua disponível para compatibilidade.

## Dependências

Na pasta `ComputerVisionPython`, instale os extras:

```powershell
python -m pip install -e '.[api,training,detection,test]'
```

O extra `detection` instala `ultralytics`. O código usa `YOLOWorld` e o checkpoint `yolov8s-worldv2.pt`, com vocabulário dinâmico de prompts, conforme o [guia oficial do YOLO-World](https://docs.ultralytics.com/models/yolo-world). Na primeira inicialização, a biblioteca precisa obter os pesos do modelo, a menos que `MFI_YOLO_WORLD_MODEL` aponte para um checkpoint local já disponível.

**Licenciamento:** a Ultralytics publica o uso comunitário sob AGPL-3.0 e exige licença Enterprise para determinados usos que não disponibilizem o projeto inteiro sob AGPL, incluindo serviços/API, SaaS, aplicações privadas e produtos comerciais. O MFI está licenciado como MIT; instalar YOLO-World não transforma automaticamente essa combinação em uma distribuição MIT-only. Confirme a compatibilidade jurídica antes de publicar, hospedar ou comercializar o serviço. Consulte https://www.ultralytics.com/license.

## Treinar o classificador de presença

Extraia o arquivo `mfi-presence-dataset.zip` na raiz do repositório MFI. A estrutura esperada é `mfi-presence-dataset/train/motor`, `train/non_motor`, `val/...` e `test/...`, com `manifest.json` na raiz do dataset.

Execute na pasta `ComputerVisionPython`:

```powershell
python -m mfi_cv.data.train_classifier `
  --dataset ..\mfi-presence-dataset `
  --output .\models\motor-presence-v1 `
  --epochs 25 `
  --batch-size 8 `
  --size 224 `
  --seed 42 `
  --device auto `
  --augment `
  --balance-classes `
  --fine-tune-last-stage `
  --initial-checkpoint .\models\web-motor-types-v2\best.pt
```

O comando transfere os pesos de base e as camadas intermediárias do checkpoint de tipos v2 que já existe no repositório. Como a saída muda de três classes de motor para `motor`/`non_motor`, somente a camada linear final é reinicializada. Isso evita depender do download de pesos ImageNet neste treinamento. `--fine-tune-last-stage` libera também o último estágio convolucional, com taxa de aprendizado menor que a camada final. O checkpoint é criado em `models/motor-presence-v1/best.pt`; a origem dos pesos e o hash do checkpoint inicial ficam registrados em `run.json`.

Avalie a partição reservada antes de configurar a API:

```powershell
python -m mfi_cv.data.evaluate_classifier `
  --dataset ..\mfi-presence-dataset `
  --checkpoint .\models\motor-presence-v1\best.pt `
  --output .\models\motor-presence-v1\evaluation.json
Get-Content .\models\motor-presence-v1\evaluation.json -Raw
```

**Limitação do dataset recebido:** as 78 fotografias originais mostram motores; os 40 exemplos `non_motor` são recortes reais de contexto sem motor visível extraídos dessas mesmas fotos. São úteis para um experimento de presença, mas não representam fotografias independentes de redutores, bombas, compressores, transformadores, ferramentas e objetos comuns. O classificador pode aprender características do fundo. Portanto, um resultado alto nesse dataset não prova rejeição geral de objetos não motores. Os limiares `0.75` e `0.90` são valores iniciais de operação, não probabilidades calibradas. Antes de tratar `non_motor` como rejeição confiável em produção, amplie o dataset com negativos independentes, variados e obtidos nos ambientes reais de uso e calibre os limiares em uma partição separada. Não rotule crops do próprio motor como negativos.

Não use o dataset binário de presença para retreinar o classificador de tipos: suas classes são `motor` e `non_motor`, não `motor_cc`, `motor_inducao` e `motor_passo`.

## Retreinar o classificador de tipos

O checkpoint `models/web-motor-types-v2/best.pt` continua sendo a referência disponível. O relatório que o acompanha tem 23 fotos de teste (20 acertos), com apenas três amostras de motor CC, 17 de indução e três de passo. Para melhorar de fato a generalização, colete fotos rotuladas de cada classe, com exemplares e sessões separados entre treino/validação/teste, e gere novamente o dataset pelo exportador do catálogo.

O treinador agora aceita `--fine-tune-last-stage`; combinado a `--balance-classes` e `--augment`, permite ajustar o último estágio da MobileNetV3 em vez de treinar somente a cabeça linear:

```powershell
python -m mfi_cv.data.train_classifier `
  --dataset .\dataset\classification `
  --output .\models\web-motor-types-v3 `
  --epochs 20 `
  --batch-size 8 `
  --size 224 `
  --seed 42 `
  --device auto `
  --augment `
  --balance-classes `
  --fine-tune-last-stage `
  --initial-checkpoint .\models\web-motor-types-v2\best.pt
```

Use esse comando somente quando `dataset\classification` contiver as três classes e exemplos independentes suficientes. Depois, avalie a partição `test` com `evaluate_classifier.py`. O checkpoint atual v2 não é sobrescrito.

## Variáveis de ambiente da API

Configure na mesma sessão PowerShell usada para iniciar a API:

```powershell
$env:MFI_PRESENCE_CHECKPOINT = (Resolve-Path .\models\motor-presence-v1\best.pt).Path
$env:MFI_CHECKPOINT = (Resolve-Path .\models\web-motor-types-v2\best.pt).Path
$env:MFI_YOLO_WORLD_MODEL = 'yolov8s-worldv2.pt'
$env:MFI_PRESENCE_THRESHOLD = '0.75'
$env:MFI_NON_MOTOR_THRESHOLD = '0.90'
$env:MFI_YOLO_CONFIDENCE = '0.25'
$env:MFI_YOLO_IMAGE_SIZE = '640'
$env:MFI_YOLO_IOU = '0.60'
python -m uvicorn mfi_cv.api:app --host 127.0.0.1 --port 8000
```

`MFI_PRESENCE_CHECKPOINT` é obrigatório para `/identify`. `MFI_CHECKPOINT` aponta para o classificador de tipos e, se omitido, a API tenta `models/web-motor-types-v2/best.pt`. `MFI_YOLO_WORLD_MODEL` aceita o nome de pesos conhecido pela Ultralytics ou um caminho local. `MFI_YOLO_PROMPTS` permite sobrescrever a lista de prompts, separados por vírgulas. `MFI_PRESENCE_THRESHOLD` (padrão 0,75) controla a aceitação de motor e `MFI_NON_MOTOR_THRESHOLD` (padrão 0,90) controla a rejeição de não motor, com limiar negativo mais conservador. `MFI_YOLO_CONFIDENCE`, `MFI_YOLO_IOU` e `MFI_YOLO_IMAGE_SIZE` controlam a detecção e a supressão de caixas duplicadas.

Valide `http://127.0.0.1:8000/pipeline/health`. A resposta só informa `status: "ok"` depois que os três componentes conseguem ser carregados. O primeiro carregamento pode demorar devido à leitura/transferência dos pesos YOLO-World.

## Contrato de `POST /identify`

Envie bytes JPEG, PNG ou WebP no corpo, com o `Content-Type` correspondente. Os limites são 8 MiB e 24 megapixels.

A resposta contém:

- `presence`: `motor`, `non_motor` ou `uncertain`.
- `pipeline_status`: `non_motor`, `uncertain`, `motor_not_located`, `identified` ou `needs_confirmation`.
- `detections`: caixas normalizadas `[0,1]`, rótulo YOLO, confiança do detector, candidatos do classificador de tipos e estado de confirmação.

Um motor presente mas não localizado recebe `motor_not_located`, nunca uma caixa fictícia. Um tipo com baixa confiança recebe `unknown`; a interface mostra a localização, mas não desenha um padrão de campo associado a um tipo incerto.

## Frontend

O frontend recebe a nova resposta pelo mesmo domínio, sem CORS:

- Vite: `MFI_API_TARGET` continua configurando a origem da API local/remota.
- Vercel: `vercel.json` agora também encaminha `/identify` e `/pipeline/health`.

Compile em `apps/web`:

```powershell
npm.cmd ci
npm.cmd run build
```

## O que a visualização representa

O detector posiciona a caixa sobre o motor localizado. O desenho SVG dentro dela é uma ilustração de padrão por tipo de motor, não uma solução numérica de Maxwell nem uma medição. O sistema de câmera não tem uma sonda Hall, dados operacionais de corrente/tensão/frequência suficientes, geometria calibrada ou parâmetros materiais para afirmar valores em teslas. A caixa agora corresponde à posição identificada, mas as linhas continuam explicitamente marcadas como conceituais e sem escala. Para exibir grandezas físicas, alimente o simulador com parâmetros reais do motor e implemente/valide um modelo eletromagnético separado da classificação visual.

## Limites conhecidos desta implementação

- O código integra o modelo YOLO-World de vocabulário aberto. Ele não é um detector treinado com caixas anotadas de motores MFI; prompts e confiança precisam de avaliação em fotos próprias antes de produção.
- O checkpoint binário de presença não é fornecido: deve ser treinado com os dados reais. O ambiente de desenvolvimento sem acesso aos pesos pré-treinados não produziu um checkpoint de qualidade aceitável, portanto nenhum peso inválido foi incluído.
- O classificador de tipos existente não foi retreinado porque o dataset binário enviado não contém rótulos de tipos suficientes e as fotos de outras classes necessárias não estão disponíveis neste pacote.
- A visualização foi localizada pela caixa YOLO; o campo continua ilustrativo. A câmera não mede campo magnético nem teslas.
