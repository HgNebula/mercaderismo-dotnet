import { Component, inject } from '@angular/core';
import { Sesion } from '../../core/sesion';

/** Marcador de posición: aquí irá la app del mercaderista (plan de hoy, mapa y marcación con cámara y GPS). */
@Component({
  selector: 'app-proximamente',
  template: `
    <main class="centro">
      <div class="vidrio caja">
        <h1>Hola, {{ sesion.usuario()?.nombre }}</h1>
        <p>La app del mercaderista (plan del día, mapa y marcación) está en construcción.</p>
        <button class="btn" (click)="sesion.salir()">Cerrar sesión</button>
      </div>
    </main>
  `,
  styles: `
    .centro { min-height: 100dvh; display: grid; place-items: center; padding: 20px; }
    .caja { max-width: 420px; display: grid; gap: 12px; padding: 28px; border-radius: 28px; text-align: center; }
    p { margin: 0; color: var(--suave); }
  `,
})
export class Proximamente {
  protected readonly sesion = inject(Sesion);
}
