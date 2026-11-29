import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

const BASE = '/api/core/aparelhos';

/** Aparelho confiável (spec 043): entrou com senha uma vez e refaz a sessão sozinho até ser revogado. */
export interface Aparelho {
  id: string;
  nome: string;
  tipo: 'navegador' | 'app';
  criadoEm: string;
  ultimoUso: string | null;
  /** O aparelho desta sessão. */
  atual: boolean;
}

@Injectable({ providedIn: 'root' })
export class AparelhosService {
  private readonly http = inject(HttpClient);

  listar(): Promise<Aparelho[]> {
    return firstValueFrom(this.http.get<Aparelho[]>(BASE));
  }

  renomear(id: string, nome: string): Promise<void> {
    return firstValueFrom(this.http.patch<void>(`${BASE}/${encodeURIComponent(id)}`, { nome }));
  }

  revogar(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${BASE}/${encodeURIComponent(id)}`));
  }

  revogarOutros(): Promise<{ revogados: number }> {
    return firstValueFrom(this.http.post<{ revogados: number }>(`${BASE}/revogar-outros`, {}));
  }
}
