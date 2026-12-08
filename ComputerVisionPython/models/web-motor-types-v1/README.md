# Classificador experimental de tipos de motor

Checkpoint inicial treinado com 58 imagens abertas da Wikimedia Commons, em três classes amplas: motor CC, motor de indução e motor de passo. Autores, licenças e páginas de origem estão em `attribution.json`.

No conjunto de teste reservado, o modelo acertou 7 de 9 imagens (77,8%). A amostra é pequena e veio de fotos da web; esse número não garante desempenho em motores reais. O modelo distingue tipos gerais, não fabricantes ou modelos comerciais, e não estima o campo magnético em teslas.

`best.pt` foi treinado com MobileNetV3 Small pré-treinada no ImageNet. `run.json` registra a configuração do treino e `evaluation.json` registra a avaliação reservada. Use o checkpoint apenas como protótipo experimental; para uso em campo, treine e valide com fotos de motores reais capturadas em condições representativas.
