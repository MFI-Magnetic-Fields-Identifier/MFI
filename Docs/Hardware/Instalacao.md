# Instalação, hardware e distribuição

## Ambiente

Abra a raiz no Unity Hub com **Unity 6.6.8f1**. O manifesto e o lock fixam AR Foundation **6.6.2**, ARCore XR Plugin **6.6.2**, XR Plug-in Management **4.7.0**, URP **17.6.0**, Input System **1.20.1** e Test Framework **1.8.0**. URP e Test Framework integram esta versão do Editor. [Pacotes Unity 6.6](https://docs.unity.com/en-us/engine/6000.6/manual/packages-list) · [AR Foundation](https://docs.unity3d.com/6000.6/Documentation/Manual/com.unity.xr.arfoundation.html) · [ARCore XR Plugin](https://docs.unity3d.com/6000.6/Documentation/Manual/com.unity.xr.arcore.html) · [Input System](https://docs.unity3d.com/6000.6/Documentation/Manual/com.unity.inputsystem.html)

As cenas `Laboratorio` e `RealidadeAumentada` usam as mesmas rotas, simulação e montagem. A cena AR abre diretamente no fluxo de rastreamento. O comando **WEG Motor AR → Configurar XR e marcadores** recria as configurações de XR se as configurações do projeto forem removidas.

## Android

1. Adicione ao mesmo Editor, via Unity Hub, **Android Build Support**, **Android SDK & NDK Tools** e **OpenJDK**.
2. Para RA, confirme que o aparelho e a versão do Android aparecem na lista do Google. Instale ou atualize o Google Play Services para RA. O aplicativo usa Android API mínima 26, ARM64, IL2CPP e OpenGL ES 3. [Dispositivos compatíveis](https://developers.google.com/ar/devices) · [Ativação do Google ARCore no Unity](https://developers.google.com/ar/develop/unity-arf/enable-arcore)
3. No Editor, selecione **WEG Motor AR → Gerar APK Android**. O arquivo é gerado em `Builds/Android/WEG-Motor-AR.apk`.
4. Para testar via USB, habilite a depuração no dispositivo e execute `adb install -r Builds/Android/WEG-Motor-AR.apk`.
5. Abra **Laboratório** primeiro e confirme a renderização 3D. Depois abra **Realidade aumentada** e conceda a permissão de câmera. O aplicativo solicita câmera ao entrar no modo AR.

O APK local usa a assinatura de desenvolvimento do Unity. Para publicação, configure assinatura de produção, identificador da organização e políticas da distribuição de destino. Use a aba **Build Profiles** para produzir o formato de distribuição exigido. [Build Android no Unity](https://docs.unity3d.com/6000.6/Documentation/Manual/android-BuildProcess.html)

## Marcadores e calibração

Imprima a imagem desejada em papel fosco, com 14 cm de largura, preservando a proporção. Os arquivos `demo-3f.png`, `demo-1f.png` e `w22-132ml.png` associam-se ao perfil homônimo. Os nomes nas entradas de `ImagensMotor.asset` são as chaves do catálogo. Use imagens com detalhe e contraste. O Google fornece `arcoreimg` para avaliar referências antes da impressão. [Recomendações para imagens ARCore](https://developers.google.com/ar/develop/augmented-images)

No XR Simulation, mantenha o botão direito do mouse pressionado para mover a câmera com **WASD** e mapear a bancada. Toque ou clique num plano horizontal para posicionar manualmente. Para reconhecer a imagem, mantenha **Usar imagens cadastradas** ativo antes de posicionar. Ao reconhecer uma imagem compatível, a sessão cria uma âncora na sua posição. **Reposicionar** libera um novo toque. **Bloquear posição** impede um novo posicionamento e **Salvar calibração** conserva escala, orientação e deslocamento. Cada nova sessão estabelece uma nova âncora espacial.

## Executar testes

Use **Window → General → Test Runner**. Execute **EditMode** e **PlayMode**. Os testes de XR Simulation aparecem no PlayMode do Editor.

```powershell
$editor = 'C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe'
& $editor -batchmode -nographics -projectPath "$PWD" -runTests -testPlatform EditMode -testResults TestResults/EditMode.xml
& $editor -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode -testResults TestResults/PlayMode.xml
```

No CI, aguarde o término de cada processo do Editor. Os relatórios usam o formato XML do Unity Test Framework.
