'use strict';

/**
 * Planta do piso 0 do terminal rodoviário e modelo de circulação da animação.
 * Os lugares (C1–C8 em dente de serra, P1 paralelo ao muro, P2–P30 em espinha), os cais operacionais e a matriz de
 * tempos (entrada → cais, cais → saída, manobra de marcha atrás) vêm do servidor em `TERMINAL`
 * (configurados no backoffice "Cais do terminal"). O canal de circulação é uma linha reta até à saída.
 */
const SimulacaoPlanta = (() => {
    const T = globalThis.TERMINAL;
    if (!T) throw new Error('Falta a configuração do terminal (TERMINAL).');

    // Metros da planta → píxeis do canvas (1100 × 500). O Y da planta cresce para norte; o do canvas, para baixo.
    const ESCALA = 4.7;
    const ORIGEM = { x: 76, y: 139, topo: 30 };
    const px = (x, y) => ({ x: (x - ORIGEM.x) * ESCALA, y: (ORIGEM.y - y) * ESCALA + ORIGEM.topo });
    const graus = g => g * Math.PI / 180;

    const VIA_Y_M = 100.8;          // eixo do canal (reto)
    /**
     * Linha de saída do desenho. Fica para lá do limite nascente da cobertura (273,5 m) para que a paragem antes da
     * marcha atrás de P26–P30 (até ≈ 293 m, mais meio autocarro) fique dentro do terminal. Os tempos cais → saída
     * continuam a ser os da matriz, medidos até ao limite nascente.
     */
    const SAIDA_X_M = 302;
    const COMPRIMENTO_M = 12;       // autocarro
    const ESTRADA_Y = px(0, VIA_Y_M).y;
    const SAIDA_X = px(SAIDA_X_M, 0).x;
    /** Píxeis por segundo simulado à velocidade em marcha à frente da matriz de tempos. */
    const VELOCIDADE = T.Parametros.VelocidadeFrenteKmH / 3.6 * ESCALA;
    /** Distância entre autocarros em fila: o comprimento do autocarro (12 m) mais 3 m de folga. */
    const ESPACAMENTO = 15 * ESCALA;
    /** Rumo do autocarro parado em cada tipo de lugar (graus na planta, Y para cima). */
    const RUMO = { Embarque: -12, EstacionamentoParalelo: 11, EstacionamentoEspinha: -48 };
    /** Da referência de entrada, junto à rotunda, até ao início do canal (≈ 18 m). */
    const PORTAO = [[101.5, 88.5], [101.5, 95.5], [104.5, 99.3], [110, VIA_Y_M]].map(([x, y]) => px(x, y));
    const naVia = xMetros => px(xMetros, VIA_Y_M);
    const FIM = naVia(SAIDA_X_M);

    const comprimento = pontos => pontos.slice(1).reduce((soma, p, i) => soma + Math.hypot(p.x - pontos[i].x, p.y - pontos[i].y), 0);

    const lugares = T.Lugares.map(l => {
        const rumo = graus(RUMO[l.Tipo] ?? 0);
        const dir = { x: Math.cos(rumo), y: Math.sin(rumo) };
        const centroM = { x: l.X - dir.x * COMPRIMENTO_M / 2, y: l.Y - dir.y * COMPRIMENTO_M / 2 };
        const centro = px(centroM.x, centroM.y);

        // Onde o autocarro deixa o canal para entrar e onde volta a ele para sair.
        let entra, recua = null, sai;
        if (!l.MarchaAtras) {
            entra = [...PORTAO, naVia(centroM.x - 15), centro];
            sai = [centro, naVia(centroM.x + 15), FIM];
        } else {
            // Ultrapassa o lugar, para no canal e recua. Na espinha para no prolongamento do eixo do lugar
            // (em P26–P30 esse ponto fica para lá do limite nascente da cobertura, mas antes da linha de saída).
            const paragemX = l.Tipo === 'EstacionamentoEspinha' ? l.X + dir.x * (l.Y - VIA_Y_M) / -dir.y : l.X + 10;
            const paragem = naVia(paragemX);
            entra = [...PORTAO, paragem];
            recua = [paragem, centro];
            sai = [centro, paragem, FIM];
        }

        return {
            id: l.Numero, codigo: l.Codigo, alias: l.Alias ?? null, nome: l.Nome ?? l.Codigo, tipo: l.Tipo, marchaAtras: l.MarchaAtras, ativo: l.Operacional,
            x: centro.x, y: centro.y, frente: px(l.X, l.Y),
            /** Rumo do autocarro parado, em radianos do canvas (positivo = sentido horário). */
            angulo: -rumo,
            comprimento: 12.6 * ESCALA, largura: 3 * ESCALA,
            distanciaEntrada: l.DistanciaEntradaMetros, distanciaSaida: l.DistanciaSaidaMetros,
            tempoEntrada: l.TempoEntradaSegundos, tempoSaida: l.TempoSaidaSegundos, manobra: l.ManobraSegundos,
            entra, recua, sai
        };
    });

    /** Cais operacionais: os únicos que entram no zonamento, nos planos e nos indicadores. */
    const cais = lugares.filter(l => l.ativo);
    const porId = new Map(lugares.map(l => [l.id, l]));
    /** Nome a mostrar de um lugar: o alias (backoffice "Cais do terminal") ou, sem alias, o código C1…P30. */
    const codigo = id => porId.get(Number(id))?.nome ?? String(id);
    const temAlias = id => !!porId.get(Number(id))?.alias;
    const prefixo = id => porId.get(Number(id))?.codigo[0];

    /** Cais operacionais do mais próximo ao mais distante da saída (distância cais → saída da matriz de tempos). */
    const ordemSaida = [...T.OrdemSaida];

    /** [1, 2, 3, 4, 9] → "C1–C4, P1". Os lugares com alias aparecem pelo alias, um a um. */
    function formatarCais(lista) {
        const partes = [];
        const ordenada = [...lista].map(Number).filter(n => porId.has(n)).sort((a, b) => a - b);
        for (let i = 0; i < ordenada.length; i++) {
            if (temAlias(ordenada[i])) { partes.push(codigo(ordenada[i])); continue; }
            let j = i;
            while (ordenada[j + 1] === ordenada[j] + 1 && !temAlias(ordenada[j + 1]) && prefixo(ordenada[j + 1]) === prefixo(ordenada[i])) j++;
            partes.push(j > i ? `${codigo(ordenada[i])}–${codigo(ordenada[j])}` : codigo(ordenada[i]));
            i = j;
        }
        return partes.join(', ') || '—';
    }

    /** Lugar (operacional ou não) que contém o ponto; entre lugares vizinhos, o de eixo mais próximo. */
    function encontrarLugar(x, y) {
        let melhor = null;
        for (const c of lugares) {
            const dx = x - c.x;
            const dy = y - c.y;
            const localX = dx * Math.cos(c.angulo) + dy * Math.sin(c.angulo);
            const localY = -dx * Math.sin(c.angulo) + dy * Math.cos(c.angulo);
            if (Math.abs(localX) > c.comprimento / 2 + 3 || Math.abs(localY) > c.largura / 2 + 3) continue;
            if (!melhor || Math.abs(localY) < melhor.desvio) melhor = { lugar: c, desvio: Math.abs(localY) };
        }
        return melhor?.lugar ?? null;
    }

    /** Cais operacional que contém o ponto, ou null. */
    function encontrarCais(x, y) {
        const lugar = encontrarLugar(x, y);
        return lugar?.ativo ? lugar : null;
    }

    /** Ponto e rumo a uma fração (0–1) do percurso. */
    function pontoNoPercurso(pontos, progresso) {
        const { x, y, angulo } = noPercurso(pontos, progresso);
        return { x, y, angulo };
    }

    /** O mesmo, com o segmento em que está e a proporção já percorrida desse segmento. */
    function noPercurso(pontos, progresso) {
        const distancias = pontos.slice(1).map((p, i) => Math.hypot(p.x - pontos[i].x, p.y - pontos[i].y));
        let restante = Math.max(0, Math.min(1, progresso)) * distancias.reduce((a, b) => a + b, 0);
        for (let i = 0; i < distancias.length; i++) {
            const distancia = distancias[i];
            if (distancia === 0) continue;
            if (restante <= distancia || i === distancias.length - 1) {
                const inicio = pontos[i], fim = pontos[i + 1];
                const proporcao = Math.min(1, restante / distancia);
                return {
                    x: inicio.x + (fim.x - inicio.x) * proporcao,
                    y: inicio.y + (fim.y - inicio.y) * proporcao,
                    angulo: Math.atan2(fim.y - inicio.y, fim.x - inicio.x),
                    segmento: i,
                    proporcao
                };
            }
            restante -= distancia;
        }
        return { ...pontos.at(-1), angulo: 0, segmento: 0, proporcao: 1 };
    }

    /** Ângulo entre dois rumos pelo caminho mais curto. */
    function entreAngulos(a, b, t) {
        const diferenca = Math.atan2(Math.sin(b - a), Math.cos(b - a));
        return a + diferenca * Math.max(0, Math.min(1, t));
    }

    /**
     * Horários de animação de cada passagem ({ id, cais, inicio, fim }) com os tempos da matriz:
     * o autocarro passa na entrada em `chegada`, fica parado no cais em `estacionado` (= chegada + entrada → cais),
     * arranca em `arranque` (= partida − cais → saída) e cruza a saída em `partida`.
     * Quem chega no mesmo instante entra em fila (o seguinte espera o intervalo de segurança) e quem parte
     * no mesmo instante sai em fila, com o mais próximo da saída à frente e todos fora do terminal até à hora de fim.
     * manobraEntrada: segundos em que a marcha atrás ocupa o canal (zero nos cais de entrada direta).
     */
    function filas(passagens) {
        const intervalo = ESPACAMENTO / VELOCIDADE;
        const dados = passagens.map(p => ({ ...p, duracaoEntrada: p.cais.tempoEntrada, duracaoSaida: p.cais.tempoSaida }));
        const porOrdem = (a, b) => String(a.id).localeCompare(String(b.id));

        let anterior = -Infinity;
        for (const d of [...dados].sort((a, b) => a.inicio - b.inicio || b.duracaoEntrada - a.duracaoEntrada || porOrdem(a, b))) {
            d.chegada = Math.max(d.inicio, anterior + intervalo);
            anterior = d.chegada;
        }
        let seguinte = Infinity;
        for (const d of [...dados].sort((a, b) => b.fim - a.fim || b.duracaoSaida - a.duracaoSaida || porOrdem(a, b))) {
            d.partida = Math.min(d.fim, seguinte - intervalo);
            seguinte = d.partida;
        }

        const resultado = new Map();
        for (const d of dados) {
            let { chegada, partida } = d;
            if (partida <= chegada) { chegada = d.inicio; partida = d.fim; }
            let estacionado = chegada + d.duracaoEntrada;
            let arranque = partida - d.duracaoSaida;
            // Permanência mais curta do que a circulação: reparte o tempo disponível entre a entrada e a saída.
            let manobraEntrada = d.cais.manobra;
            if (estacionado > arranque) {
                estacionado = arranque = chegada + (partida - chegada) * d.duracaoEntrada / (d.duracaoEntrada + d.duracaoSaida);
                manobraEntrada = d.cais.manobra * (estacionado - chegada) / d.duracaoEntrada;
            }
            resultado.set(d.id, { cais: d.cais, chegada, estacionado, arranque, partida, manobraEntrada, manobraSaida: 0 });
        }
        return resultado;
    }

    /** Posição do autocarro num instante, ou null enquanto espera a vez de entrar ou depois de sair. */
    function posicao(fila, tempo) {
        if (!fila || tempo < fila.chegada || tempo >= fila.partida) return null;
        const c = fila.cais;
        const parado = { x: c.x, y: c.y, angulo: c.angulo };

        if (tempo < fila.estacionado) {
            // Recuo: a parte da manobra que não é o tempo fixo (parado no canal antes de recuar).
            const fixo = T.Parametros.TempoFixoMarchaAtrasSegundos;
            const recuo = c.recua && c.manobra > 0 ? fila.manobraEntrada * Math.max(0, 1 - fixo / c.manobra) : 0;
            const disponivel = fila.estacionado - fila.chegada - recuo;
            const decorrido = tempo - fila.chegada;
            const total = comprimento(c.entra);
            if (decorrido < disponivel || !c.recua) {
                // À frente, à velocidade da fila (mais depressa só se o percurso desenhado não couber no tempo da matriz).
                const distancia = decorrido * Math.max(VELOCIDADE, disponivel > 0 ? total / disponivel : Infinity);
                if (distancia >= total && !c.recua) return parado;
                return pontoNoPercurso(c.entra, total > 0 ? distancia / total : 1);
            }
            // Marcha atrás até ao lugar: roda do rumo do canal para o rumo de parado.
            const q = recuo > 0 ? (decorrido - disponivel) / recuo : 1;
            const [de, ate] = c.recua;
            return { x: de.x + (ate.x - de.x) * q, y: de.y + (ate.y - de.y) * q, angulo: entreAngulos(0, c.angulo, q * 2) };
        }

        // Saída à frente, em fila: todos à mesma velocidade, a cruzar a saída exatamente em `partida`. O percurso
        // desenhado pode ser uns metros mais longo do que o da matriz: nesse caso arranca uns segundos antes de
        // `arranque` (nunca antes de estar parado) em vez de andar mais depressa do que a fila.
        const total = comprimento(c.sai);
        const duracao = Math.min(total / VELOCIDADE, fila.partida - fila.estacionado);
        if (duracao <= 0 || tempo < fila.partida - duracao) return parado;
        const distancia = total - (fila.partida - tempo) * total / duracao;
        const ponto = noPercurso(c.sai, distancia / total);
        const angulo = ponto.segmento === 0 ? entreAngulos(c.angulo, ponto.angulo, ponto.proporcao * 2) : ponto.angulo;
        return { x: ponto.x, y: ponto.y, angulo };
    }

    /** Elementos fixos do desenho, já em píxeis. */
    const desenho = {
        portao: PORTAO,
        via: { x1: PORTAO.at(-1).x - 6, x2: 1100, y: ESTRADA_Y, largura: 4.6 * ESCALA },
        saida: { x: SAIDA_X, y1: px(0, 136.5).y, y2: px(0, 92).y },
        muro: [[98, 104.3], [150, 114.2], [262, 135.8], [SAIDA_X_M, 135.8]].map(([x, y]) => px(x, y)),
        patio: [[150, VIA_Y_M + 2.3], ...T.Lugares.filter(l => l.Tipo === 'EstacionamentoEspinha').map(l => [l.X, l.Y]),
            [SAIDA_X_M, 125.4], [SAIDA_X_M, VIA_Y_M + 2.3]].map(([x, y]) => px(x, y)),
        gare: { ...px(119, 88), largura: (SAIDA_X_M - 119) * ESCALA, altura: 22 * ESCALA },
        rotunda: { ...px(91, 75), raio: 11.5 * ESCALA },
        autocarro: { comprimento: COMPRIMENTO_M * ESCALA, largura: 2.55 * ESCALA }
    };

    return {
        lugares, cais, ordemSaida, desenho, ESCALA, ESTRADA_Y, SAIDA_X, VELOCIDADE, ESPACAMENTO,
        codigo, formatarCais, encontrarLugar, encontrarCais, pontoNoPercurso, filas, posicao
    };
})();

if (typeof module !== 'undefined') module.exports = SimulacaoPlanta;
