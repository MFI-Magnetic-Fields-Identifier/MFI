# Limitações e validação

## Limitações científicas

- Os vetores e contornos mostram um campo transversal analítico com intensidade relativa. Materiais, saturação, ranhuras, perdas, correntes induzidas na gaiola, efeito pelicular e distribuição axial ficam fora da modelagem.
- A parametrização de partida monofásica e a desaceleração são cinemáticas. A alteração do capacitor ilustra a defasagem sem resolver seu circuito elétrico. A carga regula o escorregamento de referência e não gera torque nominal.
- A geometria é uma montagem procedural de referência, com cortes visuais. Alinhamento de engenharia, cotas de fabricação e fidelidade geométrica exigem um modelo autorizado e calibração física.
- A câmera fornece poses e imagem de fundo. Confirmar grandezas de manutenção ou diagnóstico requer instrumentação e procedimentos adequados.
- A calibração é local ao perfil e à instalação. Os dados operacionais vêm do provider selecionado. A simulação com entradas medidas usa hipóteses de fase e amplitude.

## Cobertura automatizada

O Unity Test Framework executa as suítes em `Assets/Tests`. EditMode cobre fórmulas trifásicas, sequência inversa, nₛ, escorregamento, superposição, divergência no interior do disco, decomposição monofásica, relógios e parâmetros extremos. Também verifica payloads, origens, amostras atrasadas e tipos de endpoint. PlayMode cobre carregamento das cenas, catálogo, peças, controles, pausa, monitoramento, reconexão TLS após interrupção e XR Simulation quando disponível.

## Execução neste ambiente

| Verificação | Resultado |
| --- | --- |
| Unity 6000.6.8f1 Windows, EditMode | 31 de 31 casos aprovados |
| Unity 6000.6.8f1 Windows, PlayMode | 6 de 6 casos aprovados |
| XR Simulation | Toque em plano, criação e calibração de âncora. Reconhecimento de imagem e seleção do monofásico |
| Reconexão local | Uma conexão TCP interrompida durante TLS foi seguida por nova tentativa MQTT |
| Windows x64 | Build gerado e inicialização do executável verificada |
| Android | O comando de build detectou a ausência do Android Build Support. Nenhum aparelho apareceu no ADB |

Os relatórios XML gerados pelo Unity ficam em `TestResults/EditMode.xml` e `TestResults/PlayMode.xml`. A verificação de rede usa um socket local. O handshake com um broker TLS real, os endpoints do gateway industrial, os marcadores impressos, a recuperação de tracking e a oclusão dependem de teste em ambiente apropriado.

## Validação em dispositivo

Em um Android da lista do Google, verifique inicialização da câmera, modo alternativo sem permissão, hit test, ancoragem, calibração, reconhecimento dos marcadores impressos, recuperação após perda de rastreamento e oclusão quando suportada. Compare a pose com uma referência física na distância de trabalho. Use **Development Build** e **Autoconnect Profiler** e observe CPU, GPU e GC nos três níveis de densidade. A meta é 30 FPS em smartphone intermediário. [Profiler do Unity](https://docs.unity3d.com/6000.6/Documentation/Manual/Profiler.html) · [Dispositivos ARCore](https://developers.google.com/ar/devices)

Para implantação industrial, valide a leitura com o gateway ou broker autorizado, incluindo rejeição de certificados inválidos, reconexão ao broker e ausência de amostras após falha da rede. Compare as amostras do painel com as séries originais. A validação FEM e a avaliação do desempenho em aparelhos Android fazem parte das etapas posteriores.
