import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthService } from './auth.service';

const sessao = (n: number) => ({ accessToken: `a-${n}`, refreshToken: `r-${n}`, user: { id: 'u', email: 'a@b.c' } });

/** Deixa as promessas encadeadas andarem até a próxima chamada HTTP aparecer. */
const andar = () => new Promise((r) => setTimeout(r));

describe('aparelho confiável na sessão da web (spec 043)', () => {
  let http: HttpTestingController;
  const router = { navigateByUrl: vi.fn() };

  function servico(): AuthService {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: Router, useValue: router }],
    });
    http = TestBed.inject(HttpTestingController);
    return TestBed.inject(AuthService);
  }

  beforeEach(() => {
    localStorage.clear();
    router.navigateByUrl.mockClear();
  });
  afterEach(() => http.verify());

  it('o login pede a autorização do aparelho e guarda a credencial', async () => {
    const auth = servico();
    const p = auth.login('a@b.c', 'senha-forte');
    const req = http.expectOne('/api/auth/login');
    expect(req.request.body).toEqual({ email: 'a@b.c', password: 'senha-forte', aparelho: { tipo: 'navegador' } });
    req.flush({ ...sessao(1), deviceToken: 'apr_1' });
    await p;
    expect(localStorage.getItem('notas.deviceToken')).toBe('apr_1');
  });

  it('refresh recusado: entra de novo pelo aparelho, sem ir para o login', async () => {
    localStorage.setItem('notas.accessToken', 'a-0');
    localStorage.setItem('notas.refreshToken', 'r-0');
    localStorage.setItem('notas.deviceToken', 'apr_1');
    const auth = servico();
    const p = auth.refreshAccessToken();
    http.expectOne('/api/auth/refresh').flush({ error: 'Sessão inválida.' }, { status: 401, statusText: 'Unauthorized' });
    await andar();
    const req = http.expectOne('/api/auth/aparelho');
    expect(req.request.body).toEqual({ deviceToken: 'apr_1' });
    req.flush(sessao(2));
    expect(await p).toBe('a-2');
    expect(localStorage.getItem('notas.refreshToken')).toBe('r-2');
    expect(localStorage.getItem('notas.deviceToken')).toBe('apr_1');
    expect(router.navigateByUrl).not.toHaveBeenCalled();
  });

  it('só com a credencial do aparelho já conta como autenticado e refaz a sessão', async () => {
    localStorage.setItem('notas.deviceToken', 'apr_1');
    const auth = servico();
    expect(auth.isAuthenticated()).toBe(true);
    const p = auth.refreshAccessToken();
    await andar();
    http.expectOne('/api/auth/aparelho').flush(sessao(3));
    expect(await p).toBe('a-3');
  });

  it('aparelho revogado: limpa tudo e vai para o login', async () => {
    localStorage.setItem('notas.refreshToken', 'r-0');
    localStorage.setItem('notas.deviceToken', 'apr_1');
    const auth = servico();
    const p = auth.refreshAccessToken();
    http.expectOne('/api/auth/refresh').flush({}, { status: 401, statusText: 'Unauthorized' });
    await andar();
    http.expectOne('/api/auth/aparelho').flush({}, { status: 401, statusText: 'Unauthorized' });
    expect(await p).toBeNull();
    expect(localStorage.getItem('notas.deviceToken')).toBeNull();
    expect(auth.isAuthenticated()).toBe(false);
    expect(router.navigateByUrl).toHaveBeenCalledWith('/login');
  });

  it('sem rede: o aparelho continua autorizado', async () => {
    localStorage.setItem('notas.refreshToken', 'r-0');
    localStorage.setItem('notas.deviceToken', 'apr_1');
    const auth = servico();
    const p = auth.refreshAccessToken();
    http.expectOne('/api/auth/refresh').error(new ProgressEvent('error'));
    await andar();
    http.expectOne('/api/auth/aparelho').error(new ProgressEvent('error'));
    expect(await p).toBeNull();
    expect(localStorage.getItem('notas.deviceToken')).toBe('apr_1');
    expect(router.navigateByUrl).not.toHaveBeenCalled();
  });

  it('sair revoga o aparelho e apaga a credencial', async () => {
    localStorage.setItem('notas.accessToken', 'a-0');
    localStorage.setItem('notas.refreshToken', 'r-0');
    localStorage.setItem('notas.deviceToken', 'apr_1');
    const auth = servico();
    const p = auth.logout();
    const req = http.expectOne('/api/auth/logout');
    expect(req.request.body).toEqual({ refreshToken: 'r-0', deviceToken: 'apr_1' });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await p;
    expect(localStorage.getItem('notas.deviceToken')).toBeNull();
    expect(auth.isAuthenticated()).toBe(false);
  });
});
