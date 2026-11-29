// @grafite/ui (spec 030/032): token do núcleo com a audiência do plug-in, trocado e renovado sozinho.
// O plug-in roda no mesmo domínio do hub, então lê a sessão que o hub guardou no localStorage.

const ACESSO = 'notas.accessToken';
const RENOVACAO = 'notas.refreshToken';
const USUARIO = 'notas.user';
const APARELHO = 'notas.deviceToken';
const MARGEM_MS = 60_000;

const guardados = new Map(); // plugin -> { token, expiraEm }
const pendentes = new Map();

function sessao() {
  return {
    acesso: localStorage.getItem(ACESSO),
    renovacao: localStorage.getItem(RENOVACAO),
    aparelho: localStorage.getItem(APARELHO),
  };
}

/** Sem sessão do hub: manda para o login dele, voltando para a página atual depois. */
export function irParaLogin() {
  const volta = encodeURIComponent(location.pathname + location.search);
  location.assign('/login?volta=' + volta);
}

async function pedirSessao(url, corpo) {
  const r = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(corpo),
  });
  if (!r.ok) return r.status;
  const c = await r.json();
  localStorage.setItem(ACESSO, c.accessToken);
  localStorage.setItem(RENOVACAO, c.refreshToken);
  localStorage.setItem(USUARIO, JSON.stringify(c.user));
  return 200;
}

/**
 * Renova a sessão do hub; se ela venceu ou foi derrubada, o aparelho confiável (spec 043) entra de novo sozinho.
 * Só um 401 descarta a credencial do aparelho.
 */
async function renovarSessao() {
  const { renovacao, aparelho } = sessao();
  if (renovacao && (await pedirSessao('/api/auth/refresh', { refreshToken: renovacao })) === 200) return true;
  if (!aparelho) return false;
  const status = await pedirSessao('/api/auth/aparelho', { deviceToken: aparelho });
  if (status === 401) localStorage.removeItem(APARELHO);
  return status === 200;
}

async function trocar(plugin, tentarRenovar = true) {
  const { acesso } = sessao();
  // Sem sessão, mas com o aparelho autorizado: refaz a sessão antes de desistir.
  if (!acesso && tentarRenovar && sessao().aparelho && (await renovarSessao())) return trocar(plugin, false);
  if (!acesso) return null;
  const r = await fetch('/api/auth/token-plugin', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + acesso },
    body: JSON.stringify({ plugin }),
  });
  if (r.status === 401 && tentarRenovar && (await renovarSessao())) return trocar(plugin, false);
  if (!r.ok) return null;
  const c = await r.json();
  const novo = { token: c.access_token, expiraEm: Date.now() + c.expires_in * 1000 };
  guardados.set(plugin, novo);
  return novo.token;
}

/** Token com aud=<plugin>, renovado um minuto antes de vencer. Null quando não há sessão no hub. */
export async function tokenDoPlugin(plugin) {
  const g = guardados.get(plugin);
  if (g && g.expiraEm - MARGEM_MS > Date.now()) return g.token;
  if (!pendentes.has(plugin)) pendentes.set(plugin, trocar(plugin).finally(() => pendentes.delete(plugin)));
  return pendentes.get(plugin);
}

/** fetch com o token do plug-in; num 401 troca o token uma vez e repete. Sem sessão, vai para o login. */
export async function fetchDoPlugin(plugin, url, init = {}) {
  for (let tentativa = 0; tentativa < 2; tentativa++) {
    const token = await tokenDoPlugin(plugin);
    if (!token) {
      irParaLogin();
      throw new Error('sem sessão no hub');
    }
    const headers = new Headers(init.headers || {});
    headers.set('Authorization', 'Bearer ' + token);
    const r = await fetch(url, { ...init, headers });
    if (r.status !== 401) return r;
    guardados.delete(plugin);
  }
  irParaLogin();
  throw new Error('sessão recusada');
}

/** Sair pela tela de um plug-in: encerra a sessão e a autorização deste aparelho, e limpa o que o hub guardou. */
export async function sairDoHub() {
  const { renovacao, aparelho } = sessao();
  for (const k of [ACESSO, RENOVACAO, USUARIO, APARELHO]) localStorage.removeItem(k);
  if (!renovacao && !aparelho) return;
  try {
    await fetch('/api/auth/logout', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken: renovacao, deviceToken: aparelho }),
      keepalive: true,
    });
  } catch { /* melhor esforço: local já saiu */ }
}

/** Só para os testes. */
export function _limpar() {
  guardados.clear();
  pendentes.clear();
}
