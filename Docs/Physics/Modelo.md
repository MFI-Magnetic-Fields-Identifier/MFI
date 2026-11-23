# Núcleo eletromagnético

## Grandezas elétricas e mecânicas

O relógio acumula ângulo elétrico φ = ∫ 2π f dt. Alterações de frequência mudam a inclinação da fase a partir do instante da mudança. As correntes trifásicas são iA = IA sen φ, iB = IB sen(φ − 2π/3) e iC = IC sen(φ + 2π/3). As amplitudes são valores de pico. A sequência ACB troca os sinais temporais de defasagem em B e C, preservando as posições espaciais dos enrolamentos.

Com P polos e p = P/2 pares de polos, a posição elétrica é pθ, onde θ é o ângulo mecânico. Em alimentação equilibrada a resultante é uma harmônica espacial que roda a f/p voltas por segundo. A velocidade síncrona em rpm tem magnitude nₛ = 120 f/P. A mecânica usa nᵣ separado e calcula s = (nₛ − nᵣ)/nₛ, com nᵣ orientado no sentido da onda. Quando nₛ = 0 o escorregamento fica indisponível.

O alvo do rotor vem da rotação manual ou de nₛ e de um escorregamento de referência ajustado pela carga. Um modelo exponencial de primeira ordem aproxima a aceleração e a desaceleração. As constantes do modelo são 0,12 s energizado e 0,75 s em desaceleração livre. O passo físico tem 1 ms. O controle de reprodução multiplica o tempo de parede separado da aquisição de telemetria.

## Enrolamento monofásico

O principal usa amplitude M no eixo elétrico α = 0. O auxiliar usa amplitude A, está a 90° elétricos no espaço e usa iAux = A sen(φ − δ). O capacitor entra como um ajuste do atraso δ. Desativá-lo leva δ a zero no modelo. Em modo partida o ramo auxiliar fica ativo enquanto |nᵣ| < 0,75 nₛ. O valor de 75% é um parâmetro didático fixo.

A representação complexa q + ju = M sen φ + jA sen(φ − δ) se decompõe em duas ondas com fatores e^(jφ) e e^(−jφ). Com o ramo auxiliar aberto, cada onda tem metade da amplitude principal. Com amplitudes iguais e δ = 90°, a onda reversa se anula. Defasagens e amplitudes intermediárias produzem contribuições desiguais. A aptidão para partida real depende do circuito, da construção e da curva torque–velocidade.

## Campo transversal

Cada bobina em eixo elétrico α contribui com o vetor de coeficientes (q,u) = i(cos α, sen α). Para 3F, os ângulos elétricos espaciais são 0, +120° e −120°. As contribuições se somam linearmente. Num disco de raio normalizado r ≤ 1, a função de corrente adotada é

```text
ψ(r,θ) = k r^p (1 − r²) / p · [q sen(pθ) − u cos(pθ)]
Bᵣ = (1/r) ∂ψ/∂θ
Bθ = −∂ψ/∂r
```

O ganho k é visual. A função é regular no centro e força fluxo radial zero em r = 1. O campo é solenoidal no interior e as linhas exibidas são curvas de nível não nulas de ψ, amostradas por bisseção nas duas raízes radiais e fechadas por lóbulo. O mapa de intensidade representa |B| com escala de 0 a 2 unidades relativas. A fronteira do disco é um artifício analítico para explicitar continuidade de fluxo. A posição das bobinas desenhadas fornece contexto construtivo e a distribuição elétrica permanece idealizada.

## Entradas medidas

O Monitoramento pode alimentar o modelo com frequência e corrente RMS **medidas** e recentes por opção explícita. A corrente de linha vira pico equivalente √2 × RMS. Para 3F esse pico é aplicado igualmente aos três canais. Para 1F a corrente de linha representa a amplitude de referência do principal e a razão do auxiliar vem do perfil. A rotação medida, quando presente, vira alvo cinemático. Se faltar uma entrada ou a amostra vencer, o Laboratório retoma os ajustes locais. As setas mantêm origem analítica e intensidade relativa.
