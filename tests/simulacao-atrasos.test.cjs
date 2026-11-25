'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
require('./terminal-fixture.cjs');
const planeador = require('../src/AppTIC.Web/wwwroot/js/simulacao-planeador.js');

const viagens = Array.from({ length: 400 }, (_, i) => ({ Id: `V${i}` }));

test('atrasos simulados são estáveis para a mesma semente e mudam com outra', () => {
    const a = planeador.gerarAtrasos(viagens, 'media', 1);
    assert.deepEqual([...a], [...planeador.gerarAtrasos(viagens, 'media', 1)]);
    assert.notDeepEqual([...a], [...planeador.gerarAtrasos(viagens, 'media', 2)]);
});

test('a intensidade aumenta a proporção e o máximo dos atrasos', () => {
    const atrasadas = intensidade => [...planeador.gerarAtrasos(viagens, intensidade, 7).values()].filter(m => m > 0);
    const [baixa, alta] = [atrasadas('baixa'), atrasadas('alta')];
    assert.ok(baixa.length < alta.length);
    assert.ok(Math.max(...baixa) <= planeador.INTENSIDADES.baixa.maximo);
    assert.ok(Math.max(...alta) <= planeador.INTENSIDADES.alta.maximo);
    assert.ok([...planeador.gerarAtrasos(viagens, 'alta', 7).values()].every(m => m >= -3));
});

test('carros fora do plano chegam à hora e o esquema com atrasos tem zonas curta, média e longa', () => {
    assert.equal(planeador.gerarAtrasos([{ Id: 'x', ForaDoPlano: true }], 'alta', 3).get('x'), 0);
    const e = planeador.esquemasPorOmissao().Atrasos;
    assert.deepEqual(e.categorias.map(c => c.id), ['Curta', 'Media', 'Longa']);
    assert.equal(Object.keys(e.cais).length, 17);
    assert.equal(planeador.categoriaPorPermanencia(e, 4), 'Curta');
    assert.equal(planeador.categoriaPorPermanencia(e, 12), 'Media');
    assert.equal(planeador.categoriaPorPermanencia(e, 60), 'Longa');
    const corpo = planeador.pedidoAtrasos(e, [], undefined, 2, 1);
    assert.equal(corpo.CapacidadeEntradaPorMinuto, 2);
    assert.equal(corpo.CapacidadeSaidaPorMinuto, 1);
    assert.equal(corpo.UltimoRecurso, true);
});
