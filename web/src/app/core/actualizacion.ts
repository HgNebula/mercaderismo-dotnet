import { Injectable, inject, signal } from '@angular/core';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { filter } from 'rxjs';

/**
 * Aviso de «hay una versión nueva».
 *
 * Cómo funciona una PWA al actualizarse: el *service worker* (un programa que el navegador guarda en el teléfono y que
 * decide qué archivos servir) compara cada tanto el `ngsw.json` publicado con el que tiene. Si cambió, descarga los archivos
 * nuevos EN SEGUNDO PLANO y avisa «VERSION_READY». La versión nueva no se aplica sola a mitad de una pantalla (podría romper
 * lo que la persona está haciendo): se muestra el aviso y, cuando toca «Actualizar», se recarga la app ya con lo nuevo.
 * No hay APK, ni «orígenes desconocidos», ni enlace nuevo que pasar: basta con publicar la web.
 */
@Injectable({ providedIn: 'root' })
export class Actualizacion {
  private readonly sw = inject(SwUpdate);

  readonly hayVersionNueva = signal(false);
  readonly actualizando = signal(false);

  constructor() {
    // En desarrollo (`ng serve`) el service worker está apagado a propósito: no hay nada que vigilar.
    if (!this.sw.isEnabled) return;

    this.sw.versionUpdates
      .pipe(filter((e): e is VersionReadyEvent => e.type === 'VERSION_READY'))
      .subscribe(() => this.hayVersionNueva.set(true));

    // Una versión corrupta en el caché no tiene arreglo: se recarga para bajarla limpia.
    this.sw.unrecoverable.subscribe(() => location.reload());

    // Se busca al abrir, cada 30 minutos y cada vez que se vuelve a la app desde otra (un mercaderista la deja abierta todo el día).
    void this.buscar();
    setInterval(() => void this.buscar(), 30 * 60 * 1000);
    document.addEventListener('visibilitychange', () => {
      if (document.visibilityState === 'visible') void this.buscar();
    });
  }

  private async buscar(): Promise<void> {
    try {
      await this.sw.checkForUpdate();
    } catch {
      /* sin conexión: se vuelve a intentar en la próxima ocasión */
    }
  }

  /** Aplica la versión ya descargada y recarga. */
  async actualizar(): Promise<void> {
    this.actualizando.set(true);
    try {
      await this.sw.activateUpdate();
    } finally {
      location.reload();
    }
  }
}
