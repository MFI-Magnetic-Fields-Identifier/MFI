# Classificador experimental MFI v2

Este checkpoint combina as 58 fotos abertas da Wikimedia Commons da versão anterior com 78 fotos de motores fornecidas pelo usuário. As fotos fornecidas foram mantidas localmente e não estão incluídas neste repositório; apenas os pesos treinados, os metadados e os relatórios foram copiados. Créditos das imagens da Wikimedia estão em `attribution.json`.

O treino balanceou as três classes e manteve uma sessão inteira das fotos fornecidas fora do treino. No grupo reservado de 14 fotos dessa sessão, o checkpoint classificou 14/14 como motores de indução; a versão anterior classificou 11/14. As sessões foram separadas por horário no nome dos arquivos; não foi possível confirmar se há motores físicos repetidos entre as sessões.

No teste original de imagens da web, este checkpoint acertou 6/9, enquanto a versão anterior acertou 7/9. A amostra é pequena; o resultado sugere ganho para o ambiente e tipos de motor das fotos fornecidas, com uma pequena queda no teste web.

O classificador identifica apenas tipos gerais (motor CC, indução e motor de passo). Ele não identifica fabricante/modelo comercial, não lê teslas e não mede o campo magnético pela câmera. Use como protótipo experimental.
