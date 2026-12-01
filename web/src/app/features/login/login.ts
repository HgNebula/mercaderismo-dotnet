import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { mensajeDe } from '../../core/api';
import { Sesion } from '../../core/sesion';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <main class="centro">
      <form class="vidrio tarjeta-login" (ngSubmit)="entrar()">
        <h1>Mercaderismo</h1>
        <p class="sub">Inicia sesión para continuar</p>

        <label class="campo">
          <span>Usuario</span>
          <input class="input" name="usuario" autocomplete="username" autocapitalize="none" required [(ngModel)]="usuario" />
        </label>

        <label class="campo">
          <span>Contraseña</span>
          <input class="input" name="clave" type="password" autocomplete="current-password" required [(ngModel)]="clave" />
        </label>

        @if (error()) {
          <p class="error-texto" role="alert">{{ error() }}</p>
        }

        <button class="btn btn-primario entrar" type="submit" [disabled]="enviando() || !usuario().trim() || !clave()">
          {{ enviando() ? 'Entrando…' : 'Ingresar' }}
        </button>
      </form>
    </main>
  `,
  styles: `
    .centro { min-height: 100dvh; display: grid; place-items: center; padding: 20px; }
    .tarjeta-login { width: 100%; max-width: 400px; display: grid; gap: 14px; padding: 32px; border-radius: 28px; }
    h1 { text-align: center; font-size: 2.2rem; letter-spacing: -0.04em; }
    .sub { margin: -8px 0 8px; text-align: center; color: var(--suave); font-weight: 600; }
    .entrar { margin-top: 6px; padding: 12px; font-size: 15px; }
  `,
})
export class Login {
  private readonly sesion = inject(Sesion);
  private readonly router = inject(Router);

  // Los campos son «señales»: así Angular sabe exactamente qué parte de la pantalla repintar cuando cambian.
  protected readonly usuario = signal('');
  protected readonly clave = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async entrar(): Promise<void> {
    this.enviando.set(true);
    this.error.set(null);
    try {
      await this.sesion.entrar(this.usuario().trim(), this.clave());
      await this.router.navigateByUrl(this.sesion.rutaInicial());
    } catch (e) {
      this.error.set(mensajeDe(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
