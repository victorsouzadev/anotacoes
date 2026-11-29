import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type Situacao = 'no-ar' | 'com-falha' | 'desligado' | 'pronto' | 'incompleto';
export type EstadoDaEtapa = 'feita' | 'pendente' | 'falhou' | 'nao-conferida';

export interface Etapa {
  nome: string;
  estado: EstadoDaEtapa;
  detalhe: string | null;
}

export interface PluginNoPainel {
  id: string;
  nome: string;
  situacao: Situacao;
  versao: string | null;
  versaoAnterior: string | null;
  health: boolean | null;
  ultimaFalha: string | null;
  congelado: boolean;
  memoriaMb: number | null;
  limiteMb: number | null;
  etapas: Etapa[];
}

export interface Recursos {
  memoriaLivreMb: number | null;
  memoriaTotalMb: number | null;
  limiteDoPluginMb: number;
  conexoesLivres: number | null;
  poolsSomados: number;
  avisos: string[];
}

export interface Painel {
  plugins: PluginNoPainel[];
  recursos: Recursos;
  avisos: string[];
}

export const ROTULO_SITUACAO: Record<Situacao, string> = {
  'no-ar': 'No ar',
  'com-falha': 'Com falha',
  desligado: 'Desligado',
  pronto: 'Pronto para ligar',
  incompleto: 'Incompleto',
};

export const ROTULO_ESTADO: Record<EstadoDaEtapa, string> = {
  feita: 'feita',
  pendente: 'pendente',
  falhou: 'falhou',
  'nao-conferida': 'não deu para conferir',
};

const ROTULO_ETAPA: Record<string, string> = {
  ci: 'CI da main',
  manifesto: 'Manifesto',
  imagem: 'Imagem publicada',
  papel: 'Papel no banco',
  schema: 'Schema no banco',
  conexao: 'Conexão',
  permissoes: 'Permissões',
  registro: 'Registro',
  'no-ar': 'No ar',
};

const NOME_CURTO: Record<string, string> = {
  ci: 'CI', manifesto: 'manifesto', imagem: 'imagem', papel: 'banco', schema: 'banco', conexao: 'banco', permissoes: 'banco', registro: 'registro',
};

/** Primeiro o que pede atenção. */
const ORDEM: Situacao[] = ['com-falha', 'incompleto', 'pronto', 'desligado', 'no-ar'];

export function rotuloDaEtapa(nome: string): string {
  return ROTULO_ETAPA[nome] ?? nome;
}

export function ordenar(plugins: PluginNoPainel[]): PluginNoPainel[] {
  return [...plugins].sort((a, b) => ORDEM.indexOf(a.situacao) - ORDEM.indexOf(b.situacao) || a.nome.localeCompare(b.nome, 'pt-BR'));
}

/** "Falta: banco, registro" para quem não está no ar; null quando nada falta ou é falha de health. */
export function oQueFalta(p: PluginNoPainel): string | null {
  if (p.situacao === 'no-ar') return null;
  const nomes = (estados: EstadoDaEtapa[]) => [
    ...new Set(p.etapas.filter((e) => estados.includes(e.estado)).map((e) => NOME_CURTO[e.nome]).filter((n): n is string => !!n)),
  ];
  const falta = nomes(['pendente', 'falhou']);
  const semConferir = nomes(['nao-conferida']).filter((n) => !falta.includes(n));
  const partes = [];
  if (falta.length) partes.push(`Falta: ${falta.join(', ')}`);
  if (semConferir.length) partes.push(`sem conferir: ${semConferir.join(', ')}`);
  return partes.length ? partes.join('; ') + '.' : null;
}

// Entregas 2 e 3 (US2 e US3): ações, revisão, confirmação e acompanhamento.
export type Acao = 'por-no-ar' | 'atualizar' | 'voltar' | 'desligar' | 'religar';
export type EstadoDaOperacao = 'preparando' | 'pedindo-pr' | 'pr-aberto' | 'aguardando-deploy' | 'concluida' | 'falhou' | 'cancelada';

export interface AcaoPossivel {
  acao: Acao;
  rotulo: string;
  /** Precisa escolher a versão na lista de /versoes. */
  escolheVersao: boolean;
  /** Versão já definida (voltar vai para a anterior; desligar não tem). */
  versao: string | null;
}

export interface VersaoDisponivel { versao: string; mensagem: string; data: string | null }

export interface Revisao {
  confirmacao: string;
  passos: string[];
  linhaAntes: string | null;
  linhaDepois: string | null;
  recursos: { memoriaLivreMb: number | null; limiteDoPluginMb: number; conexoesLivres: number | null; poolsSomados: number } | null;
  avisos: string[];
  exigeSegundaConfirmacao: boolean;
}

export interface EtapaDaOperacao { nome: string; estado: string; em: string; motivo: string | null }

export interface Operacao {
  id: string;
  pluginId: string;
  acao: Acao;
  versao: string | null;
  versaoAntes: string | null;
  estado: EstadoDaOperacao;
  etapas: EtapaDaOperacao[];
  prNumero: number | null;
  prUrl: string | null;
  criadaEm: string;
  atualizadaEm: string;
  concluidaEm: string | null;
}

export const ROTULO_ACAO: Record<Acao, string> = {
  'por-no-ar': 'Pôr no ar',
  atualizar: 'Atualizar',
  voltar: 'Voltar à anterior',
  desligar: 'Desligar',
  religar: 'Religar',
};

export const ROTULO_OPERACAO: Record<EstadoDaOperacao, string> = {
  preparando: 'Preparando o banco',
  'pedindo-pr': 'Pedindo o PR',
  'pr-aberto': 'PR aberto: falta o seu merge',
  'aguardando-deploy': 'Aguardando o deploy',
  concluida: 'Concluída',
  falhou: 'Falhou',
  cancelada: 'Cancelada',
};

/** As ações que cabem na situação do plug-in, na ordem da tela. */
export function acoesPossiveis(p: PluginNoPainel): AcaoPossivel[] {
  const a = (acao: Acao, escolheVersao: boolean, versao: string | null = null): AcaoPossivel =>
    ({ acao, rotulo: ROTULO_ACAO[acao], escolheVersao, versao });
  switch (p.situacao) {
    case 'pronto':
    case 'incompleto':
      return [a('por-no-ar', true)];
    case 'desligado':
      return [a('religar', true, p.versao)];
    default:
      return [a('atualizar', true), ...(p.versaoAnterior ? [a('voltar', false, p.versaoAnterior)] : []), a('desligar', false)];
  }
}

export function aberta(o: Operacao): boolean {
  return o.concluidaEm === null;
}

/** A recusa do painel (422, 409, 410, 503) numa frase; nulo para o resto, que vai ao mensagemDeErro. */
export function motivoDaRecusa(status: number, corpo: unknown): string | null {
  const c = (corpo ?? {}) as { regras?: string[]; operacao?: Operacao | null; pr?: number; falta?: string; motivo?: string };
  if (status === 422 && c.regras?.length) return 'Não dá: ' + c.regras.join('; ') + '.';
  if (status === 409 && c.pr) return 'Já há um PR aberto deste plug-in (#' + c.pr + '): resolva ele antes.';
  if (status === 409 && c.operacao) {
    return 'Já há uma operação aberta deste plug-in (' + (ROTULO_OPERACAO[c.operacao.estado] ?? c.operacao.estado) + ').';
  }
  if (status === 409 || status === 410) return (c.motivo ?? 'A revisão ficou velha') + '.';
  if (status === 503 && c.falta) return 'Falta ' + c.falta + '.';
  return null;
}

/** Painel de plug-ins (spec 040). */
@Injectable({ providedIn: 'root' })
export class PainelService {
  private readonly http = inject(HttpClient);

  permissao(): Promise<{ administrador: boolean }> {
    return firstValueFrom(this.http.get<{ administrador: boolean }>('/api/painel/plugins/permissao'));
  }

  listar(): Promise<Painel> {
    return firstValueFrom(this.http.get<Painel>('/api/painel/plugins'));
  }

  versoes(id: string): Promise<VersaoDisponivel[]> {
    return firstValueFrom(this.http.get<VersaoDisponivel[]>('/api/painel/plugins/' + encodeURIComponent(id) + '/versoes'));
  }

  revisar(id: string, acao: Acao, versao: string | null): Promise<Revisao> {
    return firstValueFrom(this.http.post<Revisao>('/api/painel/plugins/' + encodeURIComponent(id) + '/revisar', { acao, versao }));
  }

  executar(id: string, confirmacao: string, confirmaCongelado: boolean): Promise<Operacao> {
    return firstValueFrom(this.http.post<Operacao>('/api/painel/plugins/' + encodeURIComponent(id) + '/executar',
      { confirmacao, confirmaCongelado }));
  }

  operacoes(limite = 20): Promise<Operacao[]> {
    return firstValueFrom(this.http.get<Operacao[]>('/api/painel/plugins/operacoes?limite=' + limite));
  }
}
