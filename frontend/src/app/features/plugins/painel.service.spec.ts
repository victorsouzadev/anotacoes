import { describe, expect, it } from 'vitest';
import { Etapa, Operacao, PluginNoPainel, aberta, acoesPossiveis, motivoDaRecusa, oQueFalta, ordenar, rotuloDaEtapa } from './painel.service';

const etapa = (nome: string, estado: Etapa['estado']): Etapa => ({ nome, estado, detalhe: null });
const plugin = (p: Partial<PluginNoPainel>): PluginNoPainel => ({
  id: 'x', nome: 'X', situacao: 'incompleto', versao: null, versaoAnterior: null, health: null, ultimaFalha: null,
  congelado: false, memoriaMb: null, limiteMb: null, etapas: [], ...p,
});

describe('painel de plug-ins (spec 040)', () => {
  it('ferramenta mesclada e sem banco diz que falta banco e registro', () => {
    expect(oQueFalta(plugin({
      etapas: [etapa('ci', 'feita'), etapa('imagem', 'feita'), etapa('papel', 'pendente'), etapa('schema', 'pendente'),
        etapa('conexao', 'pendente'), etapa('permissoes', 'pendente'), etapa('registro', 'pendente'), etapa('no-ar', 'pendente')],
    }))).toBe('Falta: banco, registro.');
  });

  it('separa o que não deu para conferir', () => {
    expect(oQueFalta(plugin({ etapas: [etapa('ci', 'nao-conferida'), etapa('imagem', 'nao-conferida'), etapa('registro', 'pendente')] })))
      .toBe('Falta: registro; sem conferir: CI, imagem.');
  });

  it('quem está no ar não tem falta, e falha de health também não', () => {
    expect(oQueFalta(plugin({ situacao: 'no-ar', etapas: [etapa('registro', 'pendente')] }))).toBeNull();
    expect(oQueFalta(plugin({ situacao: 'com-falha', etapas: [etapa('registro', 'feita'), etapa('no-ar', 'falhou')] }))).toBeNull();
  });

  it('o que pede atenção vem primeiro', () => {
    const l = ordenar([plugin({ id: 'a', situacao: 'no-ar' }), plugin({ id: 'b', situacao: 'desligado' }), plugin({ id: 'c', situacao: 'com-falha' })]);
    expect(l.map((p) => p.id)).toEqual(['c', 'b', 'a']);
  });

  it('etapa desconhecida mostra o próprio nome', () => {
    expect(rotuloDaEtapa('conexao')).toBe('Conexão');
    expect(rotuloDaEtapa('nova')).toBe('nova');
  });

  it('as ações seguem a situação do plug-in', () => {
    expect(acoesPossiveis(plugin({ situacao: 'incompleto' })).map((a) => a.acao)).toEqual(['por-no-ar']);
    expect(acoesPossiveis(plugin({ situacao: 'desligado', versao: 'abc1234' }))).toEqual([
      { acao: 'religar', rotulo: 'Religar', escolheVersao: true, versao: 'abc1234' }]);
    expect(acoesPossiveis(plugin({ situacao: 'no-ar', versao: '1111111', versaoAnterior: '0000000' })).map((a) => [a.acao, a.versao]))
      .toEqual([['atualizar', null], ['voltar', '0000000'], ['desligar', null]]);
    expect(acoesPossiveis(plugin({ situacao: 'com-falha', versao: '1111111' })).map((a) => a.acao)).toEqual(['atualizar', 'desligar']);
  });

  it('a recusa do painel vira uma frase', () => {
    expect(motivoDaRecusa(422, { regras: ['a imagem ainda não foi publicada'] })).toBe('Não dá: a imagem ainda não foi publicada.');
    expect(motivoDaRecusa(409, { pr: 12 })).toContain('#12');
    expect(motivoDaRecusa(409, { operacao: { estado: 'pr-aberto' } })).toContain('falta o seu merge');
    expect(motivoDaRecusa(410, { motivo: 'a confirmação venceu' })).toBe('a confirmação venceu.');
    expect(motivoDaRecusa(503, { falta: 'o token de disparo' })).toBe('Falta o token de disparo.');
    expect(motivoDaRecusa(500, {})).toBeNull();
  });

  it('operação sem conclusão está aberta', () => {
    const op = { concluidaEm: null } as Operacao;
    expect(aberta(op)).toBe(true);
    expect(aberta({ ...op, concluidaEm: '2026-11-29T12:00:00Z' })).toBe(false);
  });
});
