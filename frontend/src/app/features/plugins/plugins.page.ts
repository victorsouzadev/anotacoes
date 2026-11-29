import { CUSTOM_ELEMENTS_SCHEMA, ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthService } from '../../core/auth.service';
import { mensagemDeErro } from '../../core/erro-http';
import { ThemeService } from '../../core/theme.service';
import { IconComponent } from '../../shared/icon';
import {
  AcaoPossivel, Operacao, Painel, PainelService, PluginNoPainel, ROTULO_ACAO, ROTULO_ESTADO, ROTULO_OPERACAO, ROTULO_SITUACAO, Revisao,
  VersaoDisponivel, aberta, acoesPossiveis, motivoDaRecusa, oQueFalta, ordenar, rotuloDaEtapa,
} from './painel.service';

/** A ação escolhida num plug-in, enquanto a revisão está aberta. */
interface Escolha extends AcaoPossivel { id: string; nome: string }

/** Painel de plug-ins (spec 040): o que está no ar, o que falta e as ações, sempre com o merge do dono no GitHub. */
@Component({
  selector: 'app-plugins-page',
  standalone: true,
  imports: [IconComponent],
  schemas: [CUSTOM_ELEMENTS_SCHEMA],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <grafite-barra atual="hub" (grafite-tema)="trocarTema($event)" (grafite-sair)="sair($event)"></grafite-barra>

      <main class="content">
        <header class="topo">
          <h1>Plug-ins</h1>
          <button type="button" class="botao" [disabled]="carregando()" (click)="carregar()">
            <app-icon name="refresh" [size]="14" /> {{ carregando() ? 'Conferindo…' : 'Conferir de novo' }}
          </button>
        </header>

        @if (negado()) {
          <p class="vazio">Esta conta não está em HUB_ADMINISTRADORES no servidor.</p>
        } @else {
          @if (erro(); as e) { <p class="alerta falha" role="alert">{{ e }}</p> }
          @if (painel(); as p) {
            @for (a of avisos(); track a) {
              <p class="alerta"><app-icon name="alert" [size]="14" /> {{ a }}</p>
            }
            <dl class="recursos">
              <div><dt>Memória livre</dt><dd>{{ p.recursos.memoriaLivreMb === null ? '—' : p.recursos.memoriaLivreMb + ' MB' }}</dd></div>
              <div><dt>Conexões livres no banco</dt><dd>{{ p.recursos.conexoesLivres ?? '—' }}</dd></div>
              <div><dt>Limite por plug-in</dt><dd>{{ p.recursos.limiteDoPluginMb }} MB</dd></div>
            </dl>

            <ul class="lista">
              @for (i of plugins(); track i.id) {
                <li>
                  <details [open]="i.situacao === 'com-falha'">
                    <summary>
                      <span class="nome">{{ i.nome }} @if (i.congelado) { <small>congelado</small> }</span>
                      <span class="selo" [class]="'selo ' + i.situacao">{{ rotulo[i.situacao] }}</span>
                      <span class="meta">
                        <code>{{ i.versao ?? 'sem versão' }}</code>
                        @if (i.memoriaMb !== null) { <span>{{ i.memoriaMb }} de {{ i.limiteMb }} MB</span> }
                        @if (falta(i); as f) { <span class="falta">{{ f }}</span> }
                      </span>
                    </summary>
                    <div class="detalhe">
                      @if (i.ultimaFalha) { <p class="falha-texto">Última falha: {{ i.ultimaFalha }}</p> }
                      <p class="linha">
                        Id <code>{{ i.id }}</code>
                        @if (i.versaoAnterior) { · versão anterior <code>{{ i.versaoAnterior }}</code> }
                        @if (i.health !== null) { · health {{ i.health ? 'responde' : 'não responde' }} }
                      </p>
                      <ul class="etapas">
                        @for (e of i.etapas; track e.nome) {
                          <li [class]="e.estado">
                            <span class="etapa-nome">{{ etapa(e.nome) }}</span>
                            <span class="etapa-estado">{{ estado[e.estado] }}</span>
                            @if (e.detalhe) { <span class="etapa-detalhe">{{ e.detalhe }}</span> }
                          </li>
                        }
                      </ul>

                      @if (abertaDo(i.id); as op) {
                        <p class="operacao" role="status">
                          <strong>{{ rotuloAcao[op.acao] }}: {{ rotuloOp[op.estado] }}</strong>
                          @if (op.prUrl) { · <a [href]="op.prUrl" target="_blank" rel="noopener">PR #{{ op.prNumero }}</a> }
                          <span class="dica">A tela confere a cada 10 s.</span>
                        </p>
                      } @else if (escolha()?.id !== i.id) {
                        <div class="acoes">
                          @for (a of acoes(i); track a.acao) {
                            <button type="button" class="botao" [class.perigo]="a.acao === 'desligar'" (click)="escolher(i, a)">{{ a.rotulo }}</button>
                          }
                        </div>
                      }

                      @if (escolha(); as e) {
                        @if (e.id === i.id) {
                          <section class="revisao" aria-live="polite">
                            <h3>{{ rotuloAcao[e.acao] }} {{ e.nome }}</h3>
                            @if (e.escolheVersao) {
                              <label class="campo">Versão
                                <select [disabled]="!!revisao()" (change)="versao.set($any($event.target).value)">
                                  <option value="">{{ carregandoVersoes() ? 'Conferindo as versões…' : 'Escolha a versão' }}</option>
                                  @for (v of versoes(); track v.versao) {
                                    <option [value]="v.versao" [selected]="v.versao === versao()">{{ v.versao }} · {{ v.mensagem }}</option>
                                  }
                                </select>
                              </label>
                              @if (!carregandoVersoes() && !versoes().length) {
                                <p class="dica">Nenhum commit da main com CI verde e imagem publicada.</p>
                              }
                            } @else if (e.versao) {
                              <p class="linha">Versão <code>{{ e.versao }}</code></p>
                            }

                            @if (revisao(); as r) {
                              <ol class="passos">
                                @for (passo of r.passos; track passo) { <li>{{ passo }}</li> }
                              </ol>
                              <p class="linha">Linha do <code>plugins.lock</code></p>
                              <pre class="diff"><span class="menos">- {{ r.linhaAntes ?? '(nenhuma)' }}</span>
<span class="mais">+ {{ r.linhaDepois }}</span></pre>
                              @if (r.recursos; as rc) {
                                <p class="linha">
                                  Memória livre {{ rc.memoriaLivreMb ?? '—' }} MB · limite do plug-in {{ rc.limiteDoPluginMb }} MB ·
                                  conexões livres {{ rc.conexoesLivres ?? '—' }}
                                </p>
                              }
                              @for (a of r.avisos; track a) {
                                <p class="alerta"><app-icon name="alert" [size]="14" /> {{ a }}</p>
                              }
                              @if (r.exigeSegundaConfirmacao) {
                                <label class="marca">
                                  <input type="checkbox" (change)="congelado.set($any($event.target).checked)" />
                                  Sei que este plug-in é congelado e quero mexer nele mesmo assim.
                                </label>
                              }
                              <div class="acoes">
                                <button type="button" class="botao primario" [disabled]="enviando() || (r.exigeSegundaConfirmacao && !congelado())"
                                        (click)="executar(e, r)">
                                  {{ enviando() ? 'Pedindo…' : 'Confirmar e abrir o PR' }}
                                </button>
                                <button type="button" class="botao" (click)="cancelar()">Cancelar</button>
                              </div>
                            } @else {
                              <div class="acoes">
                                <button type="button" class="botao primario" [disabled]="enviando() || (e.escolheVersao && !versao())" (click)="revisar(e)">
                                  {{ enviando() ? 'Conferindo…' : 'Revisar' }}
                                </button>
                                <button type="button" class="botao" (click)="cancelar()">Cancelar</button>
                              </div>
                            }
                            @if (erroDaAcao(); as m) { <p class="alerta falha" role="alert">{{ m }}</p> }
                          </section>
                        }
                      }
                    </div>
                  </details>
                </li>
              } @empty {
                <li class="vazio">Nenhum plug-in no registro.</li>
              }
            </ul>

            <section class="historico">
              <h2>Histórico</h2>
              <ul>
                @for (o of operacoes(); track o.id) {
                  <li>
                    <span class="nome">{{ rotuloAcao[o.acao] }} {{ o.pluginId }} @if (o.versao) { <code>{{ o.versao }}</code> }</span>
                    <span class="selo" [class]="'selo op-' + o.estado">{{ rotuloOp[o.estado] }}</span>
                    <span class="meta">
                      <time [attr.datetime]="o.criadaEm">{{ quando(o.criadaEm) }}</time>
                      @if (o.prUrl) { <a [href]="o.prUrl" target="_blank" rel="noopener">PR #{{ o.prNumero }}</a> }
                      @if (motivo(o); as m) { <span class="falha-texto">{{ m }}</span> }
                    </span>
                  </li>
                } @empty {
                  <li class="vazio">Nenhuma operação ainda.</li>
                }
              </ul>
            </section>
          } @else if (carregando()) {
            <p class="vazio">Conferindo o registro, o GitHub e o banco…</p>
          }
        }
      </main>
    </div>
  `,
  styles: [`
    .page { min-height: 100dvh; background: var(--bg); color: var(--text); }
    .content { max-width: 820px; margin: 0 auto; padding: 32px 28px 56px; }
    .topo { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-bottom: 20px; }
    h1 { font-size: 22px; margin: 0; }
    .botao {
      display: inline-flex; align-items: center; gap: 6px; padding: 8px 12px; min-height: 36px;
      border: 1px solid var(--border); border-radius: var(--radius-sm); background: var(--surface);
      font-size: 13px; font-weight: 600;
    }
    .botao:hover:not(:disabled) { border-color: var(--accent); }
    .botao:disabled { opacity: .6; cursor: default; }
    .alerta {
      display: flex; align-items: center; gap: 8px; margin: 0 0 10px; padding: 10px 14px;
      border: 1px solid var(--atencao); border-radius: var(--radius-sm); color: var(--atencao); font-size: 13px;
    }
    .alerta.falha { border-color: var(--danger); color: var(--danger); }
    .recursos { display: flex; flex-wrap: wrap; gap: 8px 32px; margin: 16px 0 24px; }
    .recursos dt { font-size: 12px; color: var(--text-muted); }
    .recursos dd { margin: 2px 0 0; font-size: 16px; font-weight: 600; font-variant-numeric: tabular-nums; }
    .lista, .etapas { list-style: none; margin: 0; padding: 0; }
    .lista > li { border-top: 1px solid var(--border); }
    .lista > li:last-child { border-bottom: 1px solid var(--border); }
    summary {
      display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 4px 12px; align-items: center;
      padding: 14px 4px; cursor: pointer; list-style: none;
    }
    summary::-webkit-details-marker { display: none; }
    summary:focus-visible, .botao:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
    .nome { font-weight: 600; font-size: 15px; overflow-wrap: anywhere; }
    .nome small { font-weight: 400; color: var(--text-muted); }
    .meta { grid-column: 1 / -1; display: flex; flex-wrap: wrap; gap: 4px 14px; font-size: 12.5px; color: var(--text-muted); }
    .falta { color: var(--text); }
    .selo { font-size: 12px; font-weight: 600; padding: 3px 9px; border-radius: 999px; background: var(--tag-bg); color: var(--tag-text); white-space: nowrap; }
    .selo.no-ar { background: color-mix(in srgb, var(--positivo) 14%, transparent); color: var(--positivo); }
    .selo.com-falha { background: color-mix(in srgb, var(--danger) 14%, transparent); color: var(--danger); }
    .selo.pronto, .selo.incompleto { background: color-mix(in srgb, var(--atencao) 16%, transparent); color: var(--atencao); }
    code { font-family: ui-monospace, monospace; font-size: 12px; }
    .detalhe { padding: 0 4px 18px; font-size: 13px; }
    .linha { margin: 0 0 10px; color: var(--text-muted); }
    .falha-texto { margin: 0 0 10px; color: var(--danger); overflow-wrap: anywhere; }
    .etapas li { display: grid; grid-template-columns: 160px 160px minmax(0, 1fr); gap: 2px 12px; padding: 5px 0; }
    .etapa-estado, .etapa-detalhe { color: var(--text-muted); overflow-wrap: anywhere; }
    .feita .etapa-estado { color: var(--positivo); }
    .falhou .etapa-estado { color: var(--danger); }
    .pendente .etapa-estado { color: var(--atencao); }
    .vazio { color: var(--text-muted); font-size: 14px; padding: 16px 4px; }
    .acoes { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 14px; }
    .botao.primario { background: var(--accent); border-color: var(--accent); color: var(--accent-text, #fff); }
    .botao.perigo:hover:not(:disabled) { border-color: var(--danger); color: var(--danger); }
    .operacao { margin: 14px 0 0; padding: 10px 14px; border: 1px solid var(--border); border-radius: var(--radius-sm); }
    .dica { display: block; margin-top: 4px; color: var(--text-muted); font-size: 12.5px; }
    .revisao { margin-top: 14px; padding: 14px 16px; border: 1px solid var(--border); border-radius: var(--radius-sm); background: var(--surface); }
    .revisao h3 { margin: 0 0 10px; font-size: 15px; }
    .campo { display: grid; gap: 4px; font-size: 12.5px; color: var(--text-muted); max-width: 100%; }
    .campo select { min-height: 36px; max-width: 100%; font-size: 13px; }
    .passos { margin: 12px 0; padding-left: 20px; display: grid; gap: 4px; }
    .diff { margin: 6px 0 12px; padding: 10px 12px; border-radius: var(--radius-sm); background: var(--bg); overflow-x: auto; font-size: 12px; }
    .menos { color: var(--danger); }
    .mais { color: var(--positivo); }
    .marca { display: flex; gap: 8px; align-items: flex-start; margin: 10px 0 0; font-size: 13px; }
    .historico { margin-top: 32px; }
    .historico h2 { font-size: 16px; margin: 0 0 8px; }
    .historico ul { list-style: none; margin: 0; padding: 0; }
    .historico li { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 4px 12px; padding: 10px 4px; border-top: 1px solid var(--border); }
    .selo.op-concluida { background: color-mix(in srgb, var(--positivo) 14%, transparent); color: var(--positivo); }
    .selo.op-falhou { background: color-mix(in srgb, var(--danger) 14%, transparent); color: var(--danger); }
    .selo.op-pr-aberto { background: color-mix(in srgb, var(--atencao) 16%, transparent); color: var(--atencao); }
    @media (max-width: 760px) {
      .content { padding: 20px 16px 40px; }
      .botao { min-height: 44px; }
      .etapas li { grid-template-columns: minmax(0, 1fr) auto; }
      .etapa-detalhe { grid-column: 1 / -1; }
    }
  `],
})
export class PluginsPageComponent {
  private readonly api = inject(PainelService);
  private readonly auth = inject(AuthService);
  private readonly theme = inject(ThemeService);

  readonly painel = signal<Painel | null>(null);
  readonly carregando = signal(false);
  readonly negado = signal(false);
  readonly erro = signal<string | null>(null);
  readonly plugins = computed(() => ordenar(this.painel()?.plugins ?? []));
  readonly avisos = computed(() => [...(this.painel()?.avisos ?? []), ...(this.painel()?.recursos.avisos ?? [])]);

  readonly operacoes = signal<Operacao[]>([]);
  readonly escolha = signal<Escolha | null>(null);
  readonly versoes = signal<VersaoDisponivel[]>([]);
  readonly carregandoVersoes = signal(false);
  readonly versao = signal('');
  readonly revisao = signal<Revisao | null>(null);
  readonly congelado = signal(false);
  readonly enviando = signal(false);
  readonly erroDaAcao = signal<string | null>(null);

  readonly rotulo = ROTULO_SITUACAO;
  readonly rotuloAcao = ROTULO_ACAO;
  readonly rotuloOp = ROTULO_OPERACAO;
  readonly acoes = (p: PluginNoPainel) => acoesPossiveis(p);
  readonly abertaDo = (id: string) => this.operacoes().find((o) => o.pluginId === id && aberta(o)) ?? null;
  readonly estado = ROTULO_ESTADO;
  readonly etapa = rotuloDaEtapa;
  readonly falta = (p: PluginNoPainel) => oQueFalta(p);

  constructor() {
    void this.carregar();
    void this.carregarOperacoes();
    // R9: sem webhook; com uma operação aberta, a tela confere a cada 10 s.
    const t = setInterval(() => {
      if (this.operacoes().some(aberta)) void this.carregarOperacoes();
    }, 10_000);
    inject(DestroyRef).onDestroy(() => clearInterval(t));
  }

  async carregarOperacoes(): Promise<void> {
    const antes = this.operacoes().filter(aberta).map((o) => o.id);
    try {
      const l = await this.api.operacoes();
      this.operacoes.set(l);
      // Uma operação que terminou muda a situação do plug-in: a lista é lida de novo.
      if (antes.some((id) => l.some((o) => o.id === id && !aberta(o)))) void this.carregar();
    } catch {
      // O histórico é extra: a lista continua funcionando sem ele.
    }
  }

  async escolher(p: PluginNoPainel, a: AcaoPossivel): Promise<void> {
    this.escolha.set({ ...a, id: p.id, nome: p.nome });
    this.revisao.set(null);
    this.congelado.set(false);
    this.erroDaAcao.set(null);
    this.versao.set(a.versao ?? '');
    this.versoes.set([]);
    if (!a.escolheVersao) return;
    this.carregandoVersoes.set(true);
    try {
      const v = await this.api.versoes(p.id);
      this.versoes.set(a.versao && !v.some((x) => x.versao === a.versao) ? [{ versao: a.versao, mensagem: 'versão do registro', data: null }, ...v] : v);
    } catch (e) {
      this.erroDaAcao.set(this.recusa(e, 'Ler as versões'));
    } finally {
      this.carregandoVersoes.set(false);
    }
  }

  async revisar(e: Escolha): Promise<void> {
    this.enviando.set(true);
    this.erroDaAcao.set(null);
    try {
      this.revisao.set(await this.api.revisar(e.id, e.acao, e.acao === 'desligar' ? null : this.versao() || e.versao));
    } catch (err) {
      this.erroDaAcao.set(this.recusa(err, 'Revisar'));
    } finally {
      this.enviando.set(false);
    }
  }

  async executar(e: Escolha, r: Revisao): Promise<void> {
    this.enviando.set(true);
    this.erroDaAcao.set(null);
    try {
      const op = await this.api.executar(e.id, r.confirmacao, this.congelado());
      this.operacoes.update((l) => [op, ...l.filter((o) => o.id !== op.id)]);
      this.cancelar();
    } catch (err) {
      this.revisao.set(null);
      this.erroDaAcao.set(this.recusa(err, 'Pedir o PR'));
    } finally {
      this.enviando.set(false);
    }
  }

  cancelar(): void {
    this.escolha.set(null);
    this.revisao.set(null);
    this.erroDaAcao.set(null);
  }

  motivo(o: Operacao): string | null {
    return [...o.etapas].reverse().find((e) => e.motivo)?.motivo ?? null;
  }

  quando(iso: string): string {
    return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
  }

  private recusa(e: unknown, acao: string): string {
    return (e instanceof HttpErrorResponse ? motivoDaRecusa(e.status, e.error) : null) ?? mensagemDeErro(e, acao);
  }

  async carregar(): Promise<void> {
    if (this.carregando()) return;
    this.carregando.set(true);
    this.erro.set(null);
    try {
      this.painel.set(await this.api.listar());
      this.negado.set(false);
    } catch (e) {
      if (e instanceof HttpErrorResponse && e.status === 403) this.negado.set(true);
      else this.erro.set(mensagemDeErro(e, 'Ler os plug-ins'));
    } finally {
      this.carregando.set(false);
    }
  }

  trocarTema(e: Event): void {
    e.preventDefault();
    const t = (e as CustomEvent<string>).detail;
    if (t === 'system' || t === 'light' || t === 'dark') this.theme.set(t);
  }

  sair(e: Event): void {
    e.preventDefault();
    this.auth.logout();
  }
}
