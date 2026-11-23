# Telemetria Industrial

**Conexões** configura demonstração, HTTPS, MQTT sobre TLS ou gateway HTTP industrial. Os transportes de rede usam TLS 1.2. As credenciais são de sessão e não fazem parte do perfil. O uso industrial deve adotar contas de leitura e a conectividade autorizada pela instalação.

- **HTTPS** consulta por GET a URL informada a cada dois segundos. Envia o parâmetro `motorId` com a chave do perfil. Aceita token Bearer. Redirecionamentos são desativados e o certificado é validado pelo runtime.
- **Gateway** usa o mesmo contrato HTTPS. Tradução de Modbus TCP, CLP, inversor e SCADA acontece no serviço intermediário. Nenhuma escrita ou comando de máquina faz parte do protocolo do aplicativo.
- **MQTT** usa `mqtts://servidor:8883`, MQTT 3.1.1, sessão limpa e assinatura de um tópico exato em QoS 0, com identificação do host TLS e credenciais opcionais. Exemplo de tópico `motors/{motorId}/telemetry`. A reconexão usa espera exponencial de 1 a 30 s e mantém o canal com PINGREQ. [Especificação OASIS MQTT 3.1.1](https://docs.oasis-open.org/mqtt/mqtt/v3.1.1/os/mqtt-v3.1.1-os.html)
- **Demonstração** publica a cada segundo a partir da simulação e identifica as grandezas sintéticas. Horas e torque permanecem indisponíveis nessa fonte.

## Contrato JSON

HTTPS devolve HTTP 200 com um objeto JSON UTF-8. MQTT carrega o mesmo objeto no payload de uma mensagem PUBLISH. As mensagens aceitas têm até 16 KiB. O medidor ou gateway atribui a origem. A aplicação verifica identidade, estrutura, unidades, valores finitos, faixa, duplicatas e horário. Use `timestamp` ISO 8601 com fuso explícito. Valores numéricos das séries são strings decimais com ponto.

```json
{
  "motorId": "w22-132ml",
  "timestamp": "2026-11-23T12:00:00Z",
  "state": "running",
  "signals": [
    { "key": "current", "unit": "A", "value": "21.2", "origin": "measured" },
    { "key": "frequency", "unit": "Hz", "value": "60", "origin": "measured" },
    { "key": "rpm", "unit": "rpm", "value": "1763", "origin": "measured" }
  ],
  "alarms": []
}
```

Este é um payload de exemplo. Gere datas contemporâneas à execução para amostras atuais. Estados aceitos incluem `running`, `stopped`, `alarm` e ausência do campo. Origens aceitas incluem `measured`, `calculated`, `estimated` e `simulated`. Grandezas ausentes são marcadas como indisponíveis. Um campo preenchido com zero é distinto de um campo ausente. A aplicação marca a amostra como desatualizada após oito segundos e ignora amostras iguais ou anteriores à mais recente recebida.

| Chave | Unidade |
| --- | --- |
| voltage | V |
| current | A |
| frequency | Hz |
| activePower | kW |
| apparentPower | kVA |
| powerFactor | 1 |
| rpm | rpm |
| torque | N·m |
| slip, load | % |
| temperature | °C |
| vibration | mm/s |
| hours | h |

O escorregamento pode ser derivado de frequência, polos nominais e magnitude da rotação. A inferência assume que onda e rotor giram no mesmo sentido. Uma entrada estimada ou simulada preserva essa condição na grandeza derivada.

Integrações com WEG Motor Scan ou WEGscan dependem de um contrato oficial e da autorização do fornecedor. A mesma interface de provider permite ligar um gateway REST autorizado.
