'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
require('./terminal-fixture.cjs');
const planta = require('../src/AppTIC.Web/wwwroot/js/simulacao-planta.js');
const planeador = require('../src/AppTIC.Web/wwwroot/js/simulacao-planeador.js');

test('a planta tem C1–C8 por baixo do canal e P1–P30 por cima, de poente para nascente', () => {
    assert.deepEqual(planta.lugares.map(c => c.codigo), [
        ...Array.from({ length: 8 }, (_, i) => 'C' + (i + 1)), ...Array.from({ length: 30 }, (_, i) => 'P' + (i + 1))]);
    const embarque = planta.lugares.filter(c => c.tipo === 'Embarque');
    const estacionamento = planta.lugares.filter(c => c.marchaAtras);
    assert.ok(embarque.every(c => c.y > planta.ESTRADA_Y && c.manobra === 0));
    assert.ok(estacionamento.every(c => c.y < planta.ESTRADA_Y && c.manobra === 34));
    assert.ok(embarque.every((c, i) => i === 0 || c.x > embarque[i - 1].x));
    // A espinha (P2–P30) sobe de poente para nascente e afasta-se do canal, que segue em linha reta até à saída.
    const espinha = planta.lugares.filter(c => c.tipo === 'EstacionamentoEspinha');
    assert.ok(espinha.every((c, i) => i === 0 || (c.x > espinha[i - 1].x && c.y < espinha[i - 1].y)));
    for (const c of planta.lugares) {
        assert.ok(c.sai.slice(1).every(p => p.y === planta.ESTRADA_Y), c.codigo);
        assert.equal(c.sai.at(-1).x, planta.SAIDA_X);
    }
});

test('só os cais operacionais entram na simulação, com os tempos da matriz', () => {
    assert.deepEqual(planta.cais.map(c => c.id), Array.from({ length: 17 }, (_, i) => i + 1));
    assert.deepEqual(planta.cais.map(c => c.id), planta.lugares.filter(c => c.ativo).map(c => c.id));
    assert.deepEqual(planta.cais.map(c => c.id), planeador.CAIS);
    assert.deepEqual(planta.cais.map(c => c.id).sort((a, b) => a - b),
        [...new Set([...Object.values(planeador.zonas).flat(), ...planeador.caisComuns])].sort((a, b) => a - b));
    const c1 = planta.cais[0], p1 = planta.cais[8];
    assert.deepEqual([c1.codigo, c1.tempoEntrada, c1.tempoSaida, c1.marchaAtras], ['C1', 19.3, 63.45, false]);
    assert.deepEqual([p1.codigo, p1.tempoEntrada, p1.tempoSaida, p1.marchaAtras], ['P1', 64.6, 58.72, true]);
    assert.equal(planta.formatarCais([1, 2, 3, 4, 9, 11, 12]), 'C1–C4, P1, P3–P4');
    assert.deepEqual([planta.codigo(1), planta.lugares[0].nome, planta.lugares[0].alias], ['C1', 'C1', null]);
    assert.equal(planta.encontrarCais(planta.lugares[37].x, planta.lugares[37].y), null); // P30 não está operacional
    assert.equal(planta.encontrarLugar(planta.lugares[37].x, planta.lugares[37].y).codigo, 'P30');
});

test('o autocarro fica parado no cais à hora da matriz e a marcha atrás ocupa o canal', () => {
    const cais = id => planta.cais.find(c => c.id === id);
    const filas = planta.filas([{ id: 'c', cais: cais(1), inicio: 1000, fim: 4000 }, { id: 'p', cais: cais(10), inicio: 2000, fim: 5000 }]);
    const [c, p] = [filas.get('c'), filas.get('p')];
    assert.deepEqual([c.chegada, c.estacionado, c.arranque, c.partida, c.manobraEntrada], [1000, 1019.3, 4000 - 63.45, 4000, 0]);
    assert.deepEqual([p.estacionado, p.arranque, p.manobraEntrada, p.manobraSaida], [2072.52, 5000 - 50.9, 34, 0]);
    // P2: durante o recuo está entre o canal e o lugar; depois fica no lugar, com o rumo de parado.
    const recuo = planta.posicao(p, 2072.52 - 10);
    assert.ok(recuo.y < planta.ESTRADA_Y && recuo.y > cais(10).y);
    assert.deepEqual(planta.posicao(p, 2100), { x: cais(10).x, y: cais(10).y, angulo: cais(10).angulo });
});

test('a seleção encontra todos os cais e ignora pontos fora deles', () => {
    for (const cais of planta.cais) {
        assert.equal(planta.encontrarCais(cais.x, cais.y)?.id, cais.id);
        const x = cais.x + Math.cos(cais.angulo) * (cais.comprimento / 2 - 1);
        const y = cais.y + Math.sin(cais.angulo) * (cais.comprimento / 2 - 1);
        assert.equal(planta.encontrarCais(x, y)?.id, cais.id);
    }
    assert.equal(planta.encontrarCais(10, 10), null);
});

test('o percurso animado começa e termina nos pontos indicados', () => {
    const pontos = [{ x: 0, y: 0 }, { x: 10, y: 0 }, { x: 10, y: 10 }];
    assert.deepEqual(planta.pontoNoPercurso(pontos, 0), { x: 0, y: 0, angulo: 0 });
    assert.deepEqual(planta.pontoNoPercurso(pontos, .75), { x: 10, y: 5, angulo: Math.PI / 2 });
    assert.deepEqual(planta.pontoNoPercurso(pontos, 1), { x: 10, y: 10, angulo: Math.PI / 2 });
});

test('a ordem de saída da planta coincide com a do planeador e do servidor', () => {
    assert.deepEqual(planta.ordemSaida, planeador.ORDEM_SAIDA);
});

test('autocarros que partem juntos saem em fila indiana, sem se sobreporem', () => {
    const cais = id => planta.cais.find(c => c.id === id);
    const passagens = [1, 4, 8, 12, 17].map(id => ({ id: 'b' + id, cais: cais(id), inicio: 0, fim: 3600 }));
    const filas = planta.filas(passagens);

    // Todos saem até à hora de fim, com o intervalo de segurança entre eles.
    const partidas = [...filas.values()].map(f => f.partida).sort((a, b) => a - b);
    assert.equal(partidas.at(-1), 3600);
    assert.ok(partidas.every((p, i) => i === 0 || p - partidas[i - 1] >= planta.ESPACAMENTO / planta.VELOCIDADE - 1e-9));

    for (let t = 3400; t < 3600; t += 0.5) {
        const naVia = passagens.map(p => planta.posicao(filas.get(p.id), t))
            .filter(p => p && p.y === planta.ESTRADA_Y).map(p => p.x).sort((a, b) => a - b);
        assert.ok(naVia.every((x, i) => i === 0 || x - naVia[i - 1] >= planta.ESPACAMENTO - 1e-6), 'sobreposição na via em t=' + t);
    }
});

test('autocarros que chegam juntos entram em fila e estacionam no seu cais', () => {
    const cais = id => planta.cais.find(c => c.id === id);
    const passagens = [2, 3, 5].map(id => ({ id: 'b' + id, cais: cais(id), inicio: 600, fim: 3600 }));
    const filas = planta.filas(passagens);
    assert.equal(Math.min(...[...filas.values()].map(f => f.chegada)), 600);

    for (let t = 600; t < 800; t += 0.5) {
        const pontos = passagens.map(p => planta.posicao(filas.get(p.id), t)).filter(Boolean);
        for (let i = 0; i < pontos.length; i++)
            for (let j = i + 1; j < pontos.length; j++)
                assert.ok(Math.hypot(pontos[i].x - pontos[j].x, pontos[i].y - pontos[j].y) >= 40, 'sobreposição na entrada em t=' + t);
    }
    for (const p of passagens) {
        const parado = planta.posicao(filas.get(p.id), 1800);
        assert.deepEqual([parado.x, parado.y], [p.cais.x, p.cais.y]);
        assert.equal(planta.posicao(filas.get(p.id), 3600), null);
    }
});

test('permanência curta reparte o tempo entre a entrada e a saída', () => {
    const fila = planta.filas([{ id: 'a', cais: planta.cais[0], inicio: 0, fim: 60 }]).get('a');
    assert.equal(fila.estacionado, fila.arranque);
    assert.ok(fila.chegada === 0 && fila.partida === 60 && fila.estacionado > 0 && fila.estacionado < 60);
});
