# MFI — Motor Presence Dataset

## Conteúdo

Dataset binário inicial para treinar o primeiro estágio de identificação do MFI: verificar se há um motor elétrico visível na imagem. O pacote foi montado a partir do ZIP `RV-20261208T121115Z-1-001.zip` enviado pelo usuário.

- 78 fotografias completas positivas (`motor`).
- 40 recortes negativos (`non_motor`) extraídos de regiões de contexto das mesmas fotografias.
- Total: 118 amostras.
- Imagens positivas reduzidas para no máximo 1280 px no maior lado, preservando proporção.
- Recortes negativos com 512 × 512 px.

## Distribuição

| Partição | Motor | Não motor | Total |
|---|---:|---:|---:|
| train | 44 | 22 | 66 |
| val | 11 | 8 | 19 |
| test | 23 | 10 | 33 |

As partições agrupam famílias visuais inteiras: laranja e verde em treino, creme em validação e azul em teste. As famílias foram inferidas visualmente pela sequência e aparência das fotos; não representam uma identificação confirmada de cada exemplar físico. Fotografias completas e crops derivados de uma mesma família ficam na mesma partição.

## Limitação importante da classe `non_motor`

As 78 imagens originais mostram motores. Como o ZIP não continha fotografias independentes de objetos não motores, os exemplos negativos deste pacote são recortes reais de contexto sem motor visível: superfícies de trabalho, piso, painéis/cabinetes, barreiras de segurança e trechos do ambiente industrial. **Não foram inventadas nem geradas imagens artificiais.**

Isso permite iniciar o treinamento experimental de “motor visível versus contexto sem motor”, mas não é suficiente para afirmar que o modelo rejeita qualquer objeto não motor. O conjunto ainda não contém fotografias independentes e variadas de transformadores, redutores, bombas, compressores, ferramentas, máquinas ou objetos comuns. O modelo pode aprender o fundo/ambiente da captura. Antes de usar a rejeição em produção, adicione imagens negativas independentes, variadas e rotuladas, com foco nos objetos que costumam ser confundidos com motores.

## Estrutura

```text
train/
  motor/
  non_motor/
val/
  motor/
  non_motor/
test/
  motor/
  non_motor/
manifest.json
manifest.csv
dataset_info.json
README.md
```

O `manifest.json` segue o contrato de `mfi_cv.data.classifier_dataset.read_dataset`: `classes`, `images`, `split`, `model_id`, `path`, `unit_id`, `session_id`, `group_id` e `sha256`.

## Treinamento no MFI

Copie as pastas `train`, `val` e `test` para uma pasta de dataset e execute a partir de `ComputerVisionPython` (com os extras `training` e `test` instalados):

```powershell
.\.venv\Scripts\python.exe -m mfi_cv.data.train_classifier `
  --dataset C:\caminho\para\mfi-presence-dataset `
  --output .\models\motor-presence-v1 `
  --epochs 20 --batch-size 8 --size 224 --seed 42 `
  --device auto --augment --balance-classes
```

A avaliação existente pode ser executada depois do treino: `python -m mfi_cv.data.evaluate_classifier --dataset <dataset> --checkpoint <output>\best.pt --output <output>\evaluation.json`. Confira a matriz de confusão e principalmente falsos positivos da classe `non_motor`.

Este pacote contém imagens e manifestos; não contém checkpoint treinado. O treinamento não é executado automaticamente. O checkpoint de presença deverá ser integrado à API como etapa anterior ao classificador atual de tipos (CC, indução e passo).

## Origem e direitos

As imagens completas e seus recortes são derivados exclusivamente das fotografias fornecidas pelo usuário. Não foram adicionadas imagens de terceiros. A utilização e redistribuição das fotografias originais permanecem sujeitas aos direitos e permissões do proprietário das imagens.
