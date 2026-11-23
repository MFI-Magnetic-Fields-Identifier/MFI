# WEG Motor AR

MVP em Unity para inspecionar motores de indução, visualizar o campo analítico e acompanhar telemetria. Inclui laboratório 3D, modo AR e monitoramento somente para leitura. O campo é simulado em unidades relativas. A câmera fornece imagem e rastreamento espacial.

## Comece pelo Laboratório Virtual

Nesta cópia do projeto, o executável Windows x64 está em `Builds/Windows/WEG-Motor-AR.exe`. Mantenha os arquivos da pasta `Builds/Windows` juntos. Para editar ou executar a partir do código-fonte, use o Unity.

1. Instale **Unity 6.6.8f1** pelo Unity Hub e adicione esta pasta como projeto.
2. Aguarde o Package Manager concluir a primeira importação.
3. Abra `Assets/Scenes/Laboratorio.unity` e pressione **Play**.
4. Em **Motores**, selecione **Indução monofásica**. Abra **Camadas** e ative **Onda direta** e **Onda reversa**.
5. Em **Peças**, selecione **Radial**. Use **Simulação** para alterar frequência, polos e circuito auxiliar, pausar ou avançar 1 ms físico.
6. Em **Monitoramento**, acompanhe amostras identificadas como simuladas e o histórico das grandezas.

O mouse ou um dedo gira o modelo. A roda e os botões **+** e **−** ajustam o zoom. Um toque seleciona a peça. A biblioteca contém dois perfis de demonstração e um perfil W22 Premium de 11 kW com dados de uma placa publicada pela WEG. A geometria dos três perfis é procedural. [Manual oficial da WEG, seção 2.3](https://static.weg.net/medias/downloadcenter/ha6/h39/WEG-WMO-safe-area-50033244-manual-pt-en-es.pdf)

## Realidade aumentada

- No Editor, abra `Assets/Scenes/RealidadeAumentada.unity` ou use a aba **Realidade aumentada** no Laboratório. O projeto inclui uma bancada com marcador para XR Simulation.
- No Android, use Play Services para RA em um aparelho da lista de compatibilidade. Se o provedor ou a permissão de câmera estiver indisponível, o aplicativo abre o Laboratório Virtual.
- Ative **Usar imagens cadastradas** para testar um marcador ou desative essa opção para posicionar por toque. Os PNGs em `Assets/Markers` têm largura de referência de 14 cm. Use **Alinhamento** para corrigir os eixos, a escala e a rotação. A calibração é local e vinculada ao perfil. [Dispositivos ARCore](https://developers.google.com/ar/devices) · [Configuração AR opcional](https://developers.google.com/ar/develop/unity-arf/enable-arcore)

Mantenha distância segura de máquinas energizadas ou partes móveis. Para treinamento, use o Laboratório ou posicione o marcador numa bancada. O aplicativo complementa a formação e a inspeção visual. Siga os procedimentos de segurança da instalação.

## Documentação

- [Instalação, hardware, testes e APK](Docs/Hardware/Instalacao.md)
- [Arquitetura e catálogo](Docs/Architecture/Arquitetura.md)
- [Modelo analítico e equações](Docs/Physics/Modelo.md)
- [REST, MQTT e gateways](Docs/Integrations/Telemetria.md)
- [Limitações científicas e validação](Docs/Validation/Validacao.md)
