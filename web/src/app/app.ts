import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { Actualizacion } from './core/actualizacion';
import { Avisos } from './core/avisos';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  template: `
    <router-outlet />

    <!-- Aviso de versión nueva (barra de vidrio en la parte inferior) -->
    @if (actualizacion.hayVersionNueva()) {
      <div class="vidrio barra-version" role="status">
        <span>Hay una versión nueva de la aplicación.</span>
        <button class="btn btn-primario btn-chico" [disabled]="actualizacion.actualizando()" (click)="actualizacion.actualizar()">
          {{ actualizacion.actualizando() ? 'Actualizando…' : 'Actualizar' }}
        </button>
      </div>
    }

    <!-- Avisos flotantes (esquina inferior derecha) -->
    <div class="avisos" aria-live="polite">
      @for (aviso of avisos.lista(); track aviso.id) {
        <div class="vidrio aviso" [class.aviso-error]="aviso.tipo === 'error'" role="status">{{ aviso.texto }}</div>
      }
    </div>
  `,
  styles: `
    .avisos { position: fixed; right: 16px; bottom: 16px; z-index: 100; display: flex; flex-direction: column; gap: 8px; }
    .aviso { max-width: 360px; padding: 10px 16px; border-radius: 16px; font-weight: 600; color: var(--ok); }
    .aviso-error { color: var(--error); }
    .barra-version { position: fixed; left: 50%; bottom: 16px; transform: translateX(-50%); z-index: 110; display: flex; align-items: center;
                     gap: 14px; padding: 8px 8px 8px 20px; border-radius: 999px; font-weight: 600; max-width: calc(100vw - 24px); }
  `,
})
export class App {
  protected readonly avisos = inject(Avisos);
  protected readonly actualizacion = inject(Actualizacion);
}
