# Arquitetura e catálogo

- **Domínio** em `Assets/Scripts/Domain`. A assembly C# independe do Unity. Inclui modelos de catálogo, validação, relógio físico, equações, contratos de campos e telemetria e as definições dos dez cenários.
- **Aplicação** em `Assets/Scripts/Core`. `MotorArApp` coordena os três modos, composição do modelo, seleção, simulação, dados externos e histórico de 60 amostras.
- **Visualização** em `Assets/Scripts/Visualization`. Montagem procedural em unidades dimensionadas pelo perfil, câmera orbital, inspeção de peças e malha dinâmica de vetores, contornos e mapa radial. O cálculo de campo tem cadência própria com intervalo mínimo de 83 ms na qualidade baixa e 50 ms nas demais.
- **Realidade aumentada** em `Assets/Scripts/AR`. Implementação sobre AR Foundation com pose rastreada, planos, imagens, âncora local e oclusão por profundidade quando disponível. A seleção do provider fica no XR Plug-in Management.
- **Telemetria** em `Assets/Scripts/Telemetry`. Interface `IMotorTelemetryProvider`, demonstração, HTTPS, MQTT TLS e bridge para gateways industriais que ofereçam os dados por HTTPS.
- **Apresentação** em `Assets/Scripts/UI`. Interface UI Toolkit e estilos USS, com unidades e formatação pt-BR. Os textos dos cenários e os nomes das grandezas ficam no domínio. A substituição das strings por tabelas de localização pode ser feita sem mudar as equações ou providers.

## Perfis de motor

O `MotorCatalog` é um ScriptableObject que implementa `IMotorRepository` e `IMotorIdentificationService`. O catálogo padrão fica em `Assets/Resources/Catalogo/Motores.json`. O botão **Importar JSON** aceita um objeto de perfil por operação e conserva os perfis importados no armazenamento privado do aplicativo. Para distribuir um novo perfil junto com o projeto, adicione-o à lista `profiles` nesse arquivo.

Copie um perfil de referência e troque `id`, que deve ser único. Use `kind=0` para trifásico e `kind=1` para monofásico. O circuito `auxiliary` usa 0 para aberto, 1 para permanente e 2 para partida. Arrays `volts` e `amps` devem ter o mesmo tamanho e a mesma ordem de ligação. `efficiency` usa porcentagem, `powerFactor` usa razão, `radiusM` e `bodyLengthM` usam metros. Use `demonstration=true` para números sintéticos e preencha `source` com o endereço HTTPS da documentação quando publicar um perfil de produto.

O perfil `w22-132ml` usa o exemplo de placa W22 Premium de 11 kW. Os quatro polos são inferidos de 60 Hz e 1760 rpm para a operação motora próxima de 1800 rpm. Código de encomenda, montagem e número de série dependem da unidade e da configuração. As dimensões usadas pela geometria procedural são parâmetros para a visualização. [Manual WEG, placa de exemplo na figura 2.1](https://static.weg.net/medias/downloadcenter/ha6/h39/WEG-WMO-safe-area-50033244-manual-pt-en-es.pdf)

Para associar uma imagem adicional, crie uma entrada na biblioteca XR `ImagensMotor.asset`. O nome deve corresponder ao `id` do perfil. Informe a largura física real e recompile o aplicativo.

## Pontos de extensão

- `IElectromagneticSimulation` produz um `IFieldFrame`, consultável num plano normalizado. Um adaptador futuro pode interpolar amostras FEM da mesma seção e fornecer metadados de referência e escala.
- `IMotorTelemetryProvider` recebe o perfil selecionado e disponibiliza amostras com origem e timestamp. Os providers de rede processam o transporte em segundo plano e publicam a amostra mais recente para a aplicação.
- `IMotorDataValidator` define a validação do catálogo. Um leitor CSV futuro pode mapear colunas para o mesmo `MotorProfile`.
- O módulo AR funciona com os subsistemas comuns de AR Foundation. Adicionar ARKit envolve configurar o loader e as permissões iOS e executar a validação em hardware.
