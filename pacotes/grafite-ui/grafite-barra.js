// @grafite/ui (spec 032): <grafite-barra> — a barra do hub em qualquer plug-in.
// Ferramentas (de /api/plugins), conta, tema e sair. Uso: <script type="module" src="/grafite/grafite-barra.js"></script>
// e <grafite-barra atual="dieta"></grafite-barra>.
// O hub (Angular) usa a mesma barra: os eventos "grafite-tema" e "grafite-sair" podem ser cancelados com
// preventDefault() para o app tratar (ThemeService, AuthService.logout).

import { sairDoHub } from './token-plugin.js';

const TEMA = 'theme'; // mesma chave do ThemeService do hub: 'system' | 'light' | 'dark'
const CICLO = { system: 'dark', dark: 'light', light: 'system' };
const ROTULO = { system: 'Tema: automático', dark: 'Tema: escuro', light: 'Tema: claro' };

export function aplicarTema(doc = document) {
  let t = 'system';
  try { t = localStorage.getItem(TEMA) || 'system'; } catch { /* sem storage: segue o sistema */ }
  if (t === 'light' || t === 'dark') doc.documentElement.setAttribute('data-theme', t);
  else doc.documentElement.removeAttribute('data-theme');
  return t;
}

export function proximoTema(atual) {
  return CICLO[atual] || 'dark';
}

function escapar(s) {
  return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
}

/** Itens da barra: plug-ins abrem por link comum, módulos do núcleo pelo hub. Indisponível fica marcado. */
export function itensDaBarra(lista, atual) {
  return (lista || []).map((i) => ({
    id: i.id,
    nome: i.nome,
    href: i.origem === 'plugin' ? i.rota + '/' : i.rota,
    atual: i.id === atual,
    indisponivel: i.estado !== 'no-ar',
  }));
}

const ESTILO = `
.grafite-barra { display: flex; align-items: center; gap: 8px; padding: 8px max(16px, env(safe-area-inset-right, 0px)) 8px max(16px, env(safe-area-inset-left, 0px));
  background: var(--surface); border-bottom: 1px solid var(--border); font-size: 14px; min-height: 52px; box-sizing: border-box; position: relative; z-index: 40; }
.grafite-barra a { text-decoration: none; color: var(--text-muted, var(--text)); }
.grafite-barra a[aria-current="page"] { color: var(--text); font-weight: 600; }
.grafite-barra a.off { opacity: .5; }
.grafite-barra .marca { font-family: var(--font-heading); font-size: 17px; color: var(--text); display: inline-flex; align-items: center; gap: 8px; flex: none; }
.grafite-barra .marca svg { width: 20px; height: 20px; }
.grafite-barra .itens { display: flex; gap: 4px; flex: 1; min-width: 0; overflow-x: auto; scrollbar-width: none; }
.grafite-barra .itens::-webkit-scrollbar { display: none; }
.grafite-barra .itens a { padding: 6px 10px; border-radius: 999px; white-space: nowrap; }
.grafite-barra .itens a:hover { background: color-mix(in oklab, var(--text) 7%, transparent); }
.grafite-barra .itens a[aria-current="page"] { background: color-mix(in oklab, var(--text) 10%, transparent); }
.grafite-barra details { position: relative; flex: none; }
.grafite-barra summary { list-style: none; cursor: pointer; display: inline-flex; align-items: center; gap: 6px; min-height: 40px; }
.grafite-barra summary::-webkit-details-marker { display: none; }
.grafite-barra .menu-ferr { display: none; flex: 1; min-width: 0; }
.grafite-barra .menu-ferr summary { padding: 6px 12px; border-radius: 999px; background: color-mix(in oklab, var(--text) 8%, transparent);
  color: var(--text); font-weight: 600; max-width: 100%; }
.grafite-barra .menu-ferr summary span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.grafite-barra .seta { font-size: 11px; opacity: .7; }
.grafite-barra .avatar { width: 40px; height: 40px; border-radius: 50%; justify-content: center; font-weight: 600; color: var(--text);
  background: color-mix(in oklab, var(--text) 10%, transparent); }
.grafite-barra .painel { position: absolute; top: calc(100% + 8px); background: var(--surface); border: 1px solid var(--border);
  border-radius: 16px; padding: 8px; box-shadow: 0 12px 32px rgba(0,0,0,.18); display: grid; gap: 2px; min-width: 220px; }
.grafite-barra .menu-conta .painel { right: 0; }
.grafite-barra .menu-ferr .painel { left: 0; grid-template-columns: repeat(2, minmax(0, 1fr)); width: min(320px, calc(100vw - 32px)); }
.grafite-barra .painel a, .grafite-barra .painel button { display: flex; align-items: center; min-height: 44px; padding: 0 12px; border-radius: 10px;
  color: var(--text); font: inherit; text-align: left; border: 0; background: transparent; cursor: pointer; width: 100%; box-sizing: border-box; }
.grafite-barra .painel a:hover, .grafite-barra .painel button:hover { background: color-mix(in oklab, var(--text) 7%, transparent); }
.grafite-barra .painel a[aria-current="page"] { background: color-mix(in oklab, var(--text) 10%, transparent); }
.grafite-barra .conta { color: var(--text-muted, var(--text)); font-size: 13px; padding: 8px 12px; overflow-wrap: anywhere; }
.grafite-barra hr { border: 0; border-top: 1px solid var(--border); margin: 4px 0; }
@media (max-width: 720px) {
  .grafite-barra .itens { display: none; }
  .grafite-barra .menu-ferr { display: block; }
  .grafite-barra .marca span { display: none; }
}
`;

function garantirEstilo(doc) {
  if (doc.getElementById('grafite-barra-estilo')) return;
  const s = doc.createElement('style');
  s.id = 'grafite-barra-estilo';
  s.textContent = ESTILO;
  doc.head.appendChild(s);
}

export class GrafiteBarra extends HTMLElement {
  async connectedCallback() {
    garantirEstilo(this.ownerDocument);
    this.tema = aplicarTema();
    this.lista = [];
    this.render();
    const token = localStorage.getItem('notas.accessToken');
    if (!token) return;
    try {
      const r = await fetch('/api/plugins', { headers: { Authorization: 'Bearer ' + token } });
      if (r.ok) this.lista = await r.json();
    } catch { /* sem a lista, a barra mostra só o link do hub */ }
    this.render();
  }

  render() {
    let email = '';
    try { email = JSON.parse(localStorage.getItem('notas.user') || 'null')?.email || ''; } catch { /* ignora */ }
    const itens = itensDaBarra(this.lista, this.getAttribute('atual'))
      .map((i) => `<a href="${escapar(i.href)}"${i.atual ? ' aria-current="page"' : ''}${i.indisponivel ? ' class="off" title="Indisponível agora"' : ''}>${escapar(i.nome)}</a>`)
      .join('');
    const atual = itensDaBarra(this.lista, this.getAttribute('atual')).find((i) => i.atual);
    const inicialConta = (email.trim().charAt(0) || '•').toUpperCase();
    const icone = { dark: '☾', light: '☀', system: '◐' }[this.tema] || '◐';
    this.innerHTML = `
      <nav class="grafite-barra" aria-label="Ferramentas do hub">
        <a class="marca" href="/" title="Todas as ferramentas"><svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
          <rect x="3" y="3" width="8" height="8" rx="2"/><rect x="13" y="3" width="8" height="8" rx="2"/><rect x="3" y="13" width="8" height="8" rx="2"/><rect x="13" y="13" width="8" height="8" rx="2"/></svg><span>Ferramentas</span></a>
        <details class="menu-ferr">
          <summary aria-label="Trocar de ferramenta"><span>${escapar(atual ? atual.nome : 'Ferramentas')}</span><span class="seta" aria-hidden="true">▾</span></summary>
          <div class="painel">${itens}</div>
        </details>
        <div class="itens">${itens}</div>
        <details class="menu-conta">
          <summary class="avatar" aria-label="Conta, tema e sair" title="${escapar(email)}">${escapar(inicialConta)}</summary>
          <div class="painel">
            <span class="conta">${escapar(email)}</span>
            <hr>
            <a class="config" href="/configuracoes"${this.getAttribute('atual') === 'configuracoes' ? ' aria-current="page"' : ''}>Configurações</a>
            <button type="button" class="tema">${icone}&nbsp; ${ROTULO[this.tema] || ''}</button>
            <button type="button" class="sair">Sair</button>
          </div>
        </details>
      </nav>`;
    // Um menu aberto fecha o outro e fecha ao tocar fora ou apertar Esc.
    const menus = [...this.querySelectorAll('details')];
    menus.forEach((d) => d.addEventListener('toggle', () => { if (d.open) menus.filter((o) => o !== d).forEach((o) => { o.open = false; }); }));
    if (!this.fecharFora) {
      this.fecharFora = (e) => { if (e.type === 'keydown' ? e.key === 'Escape' : !this.contains(e.target)) this.querySelectorAll('details[open]').forEach((d) => { d.open = false; }); };
      this.ownerDocument.addEventListener('click', this.fecharFora);
      this.ownerDocument.addEventListener('keydown', this.fecharFora);
    }
    this.querySelector('.tema').addEventListener('click', () => {
      const proximo = proximoTema(this.tema);
      if (!this.dispatchEvent(new CustomEvent('grafite-tema', { detail: proximo, cancelable: true }))) {
        this.tema = proximo;
        this.render();
        return;
      }
      this.tema = proximo;
      try { localStorage.setItem(TEMA, this.tema); } catch { /* ignora */ }
      aplicarTema();
      this.render();
    });
    this.querySelector('.sair').addEventListener('click', () => {
      if (!this.dispatchEvent(new CustomEvent('grafite-sair', { cancelable: true }))) return;
      // Sai de verdade: sem revogar o aparelho (spec 043), o hub entraria de novo sozinho.
      void sairDoHub().finally(() => location.assign('/login'));
    });
  }
}

if (typeof customElements !== 'undefined' && !customElements.get('grafite-barra')) {
  customElements.define('grafite-barra', GrafiteBarra);
}
