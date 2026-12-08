# MFI — pacote de implementação do pipeline

Este pacote contém as alterações de código para integrar:

- classificador binário de presença com MobileNetV3 Small;
- YOLO-World com prompts de motores, supressão de caixas duplicadas, caixas normalizadas e segunda evidência nos casos incertos;
- classificador de tipos MobileNetV3 aplicado a cada recorte localizado;
- visualização conceitual posicionada nas coordenadas reais da detecção.

O endpoint legado `/predict` permanece. A nova rota é `POST /identify`.

## Aplicar aos dois repositórios

Extraia este ZIP em uma pasta temporária. Mantenha os repositórios MFI e MFI-App clonados localmente e execute em PowerShell ou CMD com Python 3.11+:

```powershell
python .\apply_mfi_changes.py `
  --backend-root "C:\caminho\para\MFI" `
  --frontend-root "C:\caminho\para\MFI-App"
```

O instalador extrai o dataset binário incluído no pacote para `MFI/mfi-presence-dataset` (sem substituir um dataset que já tenha `manifest.json`) e faz backup dos arquivos que substitui em `.mfi-backup-AAAAMMDD-HHMMSS` dentro do repositório MFI. Ele modifica o registro do router no `api.py`, adiciona a dependência opcional `detection`, ativa o treinamento por transferência de pesos, copia os novos módulos e atualiza o frontend/proxy.

Depois, siga `MFI-PIPELINE.md` no repositório MFI para instalar dependências, treinar o checkpoint binário com o MobileNetV3 existente, configurar os modelos e executar os dois serviços.

## Arquivos incluídos

`ComputerVisionPython/src/mfi_cv/data/presence_classifier.py` — etapa de presença binária e limiares diferentes para aceitar/rejeitar.

`ComputerVisionPython/src/mfi_cv/data/object_detector.py` — detector YOLO-World e normalização/supressão das caixas.

`ComputerVisionPython/src/mfi_cv/pipeline_api.py` — `/identify` e `/pipeline/health`.

`ComputerVisionPython/tests/test_pipeline_api.py` e `test_presence_classifier.py` — testes das transições e dos limiares de presença.

`apps/web/src/features/identification/*` — contrato HTTP, estados da identificação, overlays localizados e dados do catálogo.

`apps/web/vercel.json` e `vite.config.mjs` — encaminhamento das novas rotas.

## Limitações que não podem ser ocultadas

- O dataset binário recebido contém 78 fotos positivas de motores e 40 recortes negativos de contexto, não um conjunto variado de fotos independentes de equipamentos não motores. Ele está pronto para treino experimental, não prova rejeição de qualquer objeto.
- O checkpoint binário de presença precisa ser treinado localmente. O pacote não inclui pesos treinados inventados. O treinador transfere os pesos compatíveis do MobileNetV3 Small `web-motor-types-v2/best.pt` que já existe no repositório, evitando download de ImageNet, e salva o novo checkpoint ao fim do treino.
- YOLO-World usa vocabulário aberto e pesos pré-treinados; não é um detector MFI treinado com caixas anotadas do seu equipamento. Precisa de validação com fotos independentes do ambiente real.
- O classificador de tipos v2 não foi refeito porque o dataset de presença não tem rótulos suficientes para CC, indução e passo. O treinador recebeu fine-tuning do último estágio e transferência de pesos, mas precisa de um dataset de tipos equilibrado para gerar um novo checkpoint.
- A caixa do detector agora posiciona a visualização. As linhas continuam conceituais, sem escala, e não são medição de campo magnético nem valores em teslas.
- Ultralytics YOLO é AGPL-3.0; para certos usos privados, SaaS ou comerciais a Ultralytics exige Enterprise. Confira o licenciamento antes de publicar/implantar: https://www.ultralytics.com/license.

Não foram incluídas imagens sintéticas como dados de treinamento nem pesos artificiais nos diretórios de modelos.
