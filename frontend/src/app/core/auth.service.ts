import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { desktopKey, isDesktop } from './desktop';

export interface AuthUser {
  id: string;
  email: string;
}

interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  user: AuthUser;
  /** Credencial do aparelho (spec 043): só vem no login. */
  deviceToken?: string;
}

const ACCESS_KEY = 'notas.accessToken';
const REFRESH_KEY = 'notas.refreshToken';
const USER_KEY = 'notas.user';
/** Credencial do aparelho confiável (spec 043): refaz a sessão sem senha até o aparelho ser revogado. */
const DEVICE_KEY = 'notas.deviceToken';
/** Pedido de autorização deste navegador, mandado junto com a senha. */
const APARELHO = { tipo: 'navegador' };

@Injectable({ providedIn: 'root' })
export class AuthService {
  private accessToken = signal<string | null>(localStorage.getItem(ACCESS_KEY));
  private refreshTokenValue = signal<string | null>(localStorage.getItem(REFRESH_KEY));
  user = signal<AuthUser | null>(this.readStoredUser());

  private deviceToken = signal<string | null>(localStorage.getItem(DEVICE_KEY));

  /** Com a credencial do aparelho, a sessão se refaz na primeira chamada que voltar 401. */
  isAuthenticated = computed(() => this.accessToken() !== null || this.deviceToken() !== null);

  private refreshInFlight: Promise<string | null> | null = null;

  constructor(private http: HttpClient, private router: Router) {}

  private readStoredUser(): AuthUser | null {
    const raw = localStorage.getItem(USER_KEY);
    return raw ? (JSON.parse(raw) as AuthUser) : null;
  }

  getAccessToken(): string | null {
    return this.accessToken();
  }

  getRefreshToken(): string | null {
    return this.refreshTokenValue();
  }

  private persist(res: AuthResponse) {
    this.accessToken.set(res.accessToken);
    this.refreshTokenValue.set(res.refreshToken);
    this.user.set(res.user);
    localStorage.setItem(ACCESS_KEY, res.accessToken);
    localStorage.setItem(REFRESH_KEY, res.refreshToken);
    localStorage.setItem(USER_KEY, JSON.stringify(res.user));
    if (res.deviceToken) {
      this.deviceToken.set(res.deviceToken);
      localStorage.setItem(DEVICE_KEY, res.deviceToken);
    }
  }

  private limpar(): void {
    this.accessToken.set(null);
    this.refreshTokenValue.set(null);
    this.deviceToken.set(null);
    this.user.set(null);
    for (const k of [ACCESS_KEY, REFRESH_KEY, USER_KEY, DEVICE_KEY]) localStorage.removeItem(k);
  }

  async register(email: string, password: string): Promise<void> {
    const res = await firstValueFrom(
      this.http.post<AuthResponse>('/api/auth/register', { email, password, aparelho: APARELHO }),
    );
    this.persist(res);
  }

  async login(email: string, password: string): Promise<void> {
    const res = await firstValueFrom(
      this.http.post<AuthResponse>('/api/auth/login', { email, password, aparelho: APARELHO }),
    );
    this.persist(res);
  }

  /** Programa desktop: um usuário local, sem senha — a chave da janela basta. */
  async loginLocal(): Promise<void> {
    const res = await firstValueFrom(
      this.http.post<AuthResponse>('/api/auth/local', {}, { headers: { 'X-Desktop-Key': desktopKey() } }),
    );
    this.persist(res);
  }

  async logout(): Promise<void> {
    const refreshToken = this.refreshTokenValue();
    const deviceToken = localStorage.getItem(DEVICE_KEY);
    this.limpar();
    if (refreshToken || deviceToken) {
      try {
        // Sair também encerra a autorização deste aparelho: o próximo acesso pede senha.
        await firstValueFrom(this.http.post('/api/auth/logout', { refreshToken, deviceToken }));
      } catch {
        /* melhor esforço */
      }
    }
    this.router.navigateByUrl('/login');
  }

  /** Limpa a sessão local (sem chamar a API) e manda o usuário para o login. */
  private clearSessionAndRedirect(): void {
    if (isDesktop()) {
      // no desktop não há tela de login: a sessão se refaz sozinha na próxima navegação
      void this.loginLocal().catch(() => undefined);
      return;
    }
    this.limpar();
    this.router.navigateByUrl('/login');
  }

  /**
   * Refaz a sessão com a credencial do aparelho (spec 043). Só um 401 descarta a credencial: sem rede, o aparelho
   * continua autorizado e tenta de novo depois.
   */
  private async entrarPeloAparelho(): Promise<'ok' | 'recusado' | 'falhou'> {
    const deviceToken = localStorage.getItem(DEVICE_KEY);
    if (!deviceToken) return 'recusado';
    try {
      const res = await firstValueFrom(this.http.post<AuthResponse>('/api/auth/aparelho', { deviceToken }));
      this.persist(res);
      return 'ok';
    } catch (e) {
      return e instanceof HttpErrorResponse && e.status === 401 ? 'recusado' : 'falhou';
    }
  }

  /** Troca o refresh token atual por um novo par; deduplicado entre chamadas concorrentes. */
  async refreshAccessToken(): Promise<string | null> {
    if (this.refreshInFlight) return this.refreshInFlight;
    // Relê do localStorage (não só o signal em memória): outra aba pode já ter
    // rotacionado o refresh token, e usar o antigo aciona a detecção de reuso
    // no backend, derrubando a sessão de todas as abas.
    const refreshToken = localStorage.getItem(REFRESH_KEY);
    if (refreshToken && refreshToken !== this.refreshTokenValue()) {
      this.refreshTokenValue.set(refreshToken);
    }
    if (!refreshToken && isDesktop()) {
      try {
        await this.loginLocal();
        return this.accessToken();
      } catch {
        return null;
      }
    }
    if (!refreshToken && !localStorage.getItem(DEVICE_KEY)) {
      // Sem token de acesso, refresh nem aparelho: a sessão nunca existiu ou foi perdida
      // (ex.: storage limpo). Mandar para o login em vez de falhar em silêncio.
      this.clearSessionAndRedirect();
      return null;
    }

    this.refreshInFlight = (async () => {
      try {
        if (!refreshToken) throw new Error('sem refresh');
        const res = await firstValueFrom(
          this.http.post<AuthResponse>('/api/auth/refresh', { refreshToken }),
        );
        this.persist(res);
        return res.accessToken;
      } catch {
        // Sessão vencida ou derrubada (30 dias parado, reuso entre abas): o aparelho confiável entra de novo sozinho.
        const peloAparelho = await this.entrarPeloAparelho();
        if (peloAparelho === 'ok') return this.accessToken();
        if (peloAparelho === 'falhou') return null;
        if (isDesktop()) {
          try {
            await this.loginLocal();
            return this.accessToken();
          } catch {
            return null;
          }
        }
        this.clearSessionAndRedirect();
        return null;
      } finally {
        this.refreshInFlight = null;
      }
    })();
    return this.refreshInFlight;
  }
}
