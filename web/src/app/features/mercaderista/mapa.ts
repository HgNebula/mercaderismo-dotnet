import { Component, ElementRef, OnDestroy, afterNextRender, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import * as L from 'leaflet';
import { Avisos } from '../../core/avisos';
import { Jornada, Visita } from '../../core/local/jornada';
import { MARGEN_METROS, Punto, distanciaMetros, textoDistancia, textoDuracion } from '../../shared/geo';
import { etiquetaEstado } from '../../shared/fechas';
import { Gps } from './gps';
import { RutaCalculada, Rutas, metrosRestantes } from './rutas';

const COLORES: Record<string, string> = {
  PENDIENTE: '#d97706', EN_CURSO: '#504141', REALIZADA: '#16a34a', NO_REALIZADA: '#761f21', POR_REVISAR: '#ea580c',
};
/** Si la persona se aleja más de esto del camino calculado, se recalcula. */
const DESVIO_RECALCULAR_M = 80;

interface Seguimiento {
  planId: number;
  ruta: RutaCalculada | null;
  calculando: boolean;
}

/**
 * El mapa: la ruta del día (paradas numeradas unidas por una línea) y, al tocar una parada, el seguimiento hacia ella
 * «tipo Uber»: camino por calles, distancia y tiempo que faltan actualizándose con el GPS, la cámara que te sigue,
 * y al estar a ≤ 200 m el panel cambia a «Llegaste» con el botón de marcar. La distancia que se muestra es solo guía:
 * la que valida la marcación la calcula el servidor.
 */
@Component({
  selector: 'app-mapa',
  template: `
    <div class="mapa-pantalla"><div #lienzo class="lienzo"></div></div>

    <!-- Seguimiento activo: distancia grande arriba -->
    @if (destino(); as d) {
      <section class="liquido hud" aria-live="polite">
        @if (llegaste()) {
          <span class="distancia" style="color: var(--ok)">¡Llegaste!</span>
        } @else {
          <span class="distancia">{{ restanteTexto() }}</span>
        }
        <p class="detalle">
          @if (llegaste()) { {{ d.plan.nombre }} }
          @else if (seguimiento()?.calculando && !seguimiento()?.ruta) { Calculando ruta… }
          @else if (!gps.posicion()) { Buscando tu ubicación… }
          @else { {{ duracionTexto() }} · {{ d.plan.nombre }} }
        </p>
        <button class="liquido boton-redondo cerrar" (click)="terminar()" aria-label="Cancelar ruta">
          <svg viewBox="0 0 24 24"><path d="M6 6l12 12M18 6 6 18" /></svg>
        </button>
      </section>
    }

    <!-- Panel inferior -->
    @if (elegida(); as v) {
      <section class="liquido hoja" [class.llegada]="llegaste() && destino() === v">
        <span class="etiqueta">{{ v.plan.codigo }} · {{ etiqueta(v.estado) }}</span>
        <h2>{{ v.plan.nombre }}</h2>
        <p>{{ v.plan.direccion }}</p>
        @if (!seguimiento() && distanciaDirecta(v) !== null) {
          <p style="font-weight:700; color: var(--texto)">A {{ textoDistancia(distanciaDirecta(v)!) }} de ti</p>
        }
        <div class="botones">
          @if (v.accion && (llegaste() && destino() === v)) {
            <button class="btn btn-primario" (click)="marcar(v)">Marcar {{ v.accion === 'SALIDA' ? 'salida' : 'entrada' }}</button>
          } @else if (v.accion && !seguimiento()) {
            <button class="btn btn-primario" (click)="iniciar(v)">Iniciar ruta</button>
          } @else if (v.accion && seguimiento()) {
            <button class="btn" (click)="marcar(v)">Marcar {{ v.accion === 'SALIDA' ? 'salida' : 'entrada' }}</button>
          }
          @if (!seguimiento()) {
            <button class="btn" (click)="elegir(null)">Cerrar</button>
          }
        </div>
        @if (seguimiento() && seguimiento()!.ruta && !seguimiento()!.ruta!.porCalles) {
          <p style="font-size:12px">Sin servicio de rutas: la línea es recta. La distancia sigue siendo válida.</p>
        }
      </section>
    } @else if (jornada.total() > 0) {
      <section class="liquido chip-estado" style="top:auto; bottom: calc(env(safe-area-inset-bottom) + 108px)">
        Toca una parada para ver la ruta
      </section>
    }

    <button class="liquido boton-redondo centrar" [class.con-hoja]="!!elegida()" (click)="centrarEnMi()" aria-label="Centrar en mi ubicación">
      <svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="3" /><path d="M12 2v3M12 19v3M2 12h3M19 12h3" /><circle cx="12" cy="12" r="7" /></svg>
    </button>
  `,
  styles: `:host { display: block; }`,
})
export class Mapa implements OnDestroy {
  protected readonly jornada = inject(Jornada);
  protected readonly gps = inject(Gps);
  private readonly rutas = inject(Rutas);
  private readonly router = inject(Router);
  private readonly consulta = inject(ActivatedRoute).snapshot.queryParamMap;
  private readonly avisos = inject(Avisos);

  private readonly lienzo = viewChild.required<ElementRef<HTMLDivElement>>('lienzo');
  protected readonly textoDistancia = textoDistancia;
  protected readonly etiqueta = etiquetaEstado;

  protected readonly seleccion = signal<number | null>(null);
  protected readonly seguimiento = signal<Seguimiento | null>(null);
  protected readonly restante = signal<number | null>(null);
  protected readonly llegaste = signal(false);

  protected readonly elegida = computed(() => {
    const id = this.seleccion();
    return id === null ? null : (this.jornada.visita(id) ?? null);
  });
  protected readonly destino = computed(() => {
    const s = this.seguimiento();
    return s ? (this.jornada.visita(s.planId) ?? null) : null;
  });
  protected readonly restanteTexto = computed(() => {
    const r = this.restante();
    return r === null ? '—' : textoDistancia(r);
  });
  protected readonly duracionTexto = computed(() => {
    const ruta = this.seguimiento()?.ruta;
    const r = this.restante();
    if (!ruta || r === null || ruta.metros <= 0) return 'Llegas pronto';
    return `Llegas en ${textoDuracion(ruta.segundos * Math.min(1, r / ruta.metros))}`;
  });

  // ---- Leaflet (imperativo: el mapa vive fuera de la plantilla de Angular) ----
  private mapa: L.Map | null = null;
  private readonly pines = new Map<number, L.Marker>();
  private capaDia: L.Polyline | null = null;
  private capaGuia: L.LayerGroup | null = null;
  private pinYo: L.Marker | null = null;
  private circuloPrecision: L.Circle | null = null;
  private seguir = true;
  private ultimoCalculo = 0;
  private liberarGps: (() => void) | null = null;
  private parametrosPendientes = true;
  private ajustadoInicial = false;

  constructor() {
    this.liberarGps = this.gps.usar();

    afterNextRender(() => this.crearMapa());

    // Paradas y línea del día: se redibujan cuando cambia el plan o su estado
    effect(() => {
      const visitas = this.jornada.visitas();
      const elegida = this.seleccion();
      untracked(() => this.dibujarParadas(visitas, elegida));
    });

    // Cada lectura del GPS: punto azul + seguimiento
    effect(() => {
      const p = this.gps.posicion();
      if (p) untracked(() => this.alMoverme(p));
    });

    // Parámetros de la URL (?plan=3&ir=1), cuando ya hay visitas cargadas desde IndexedDB
    effect(() => {
      const hay = this.jornada.total() > 0;
      if (hay && this.parametrosPendientes) {
        this.parametrosPendientes = false;
        untracked(() => this.aplicarParametros());
      }
    });
  }

  ngOnDestroy(): void {
    this.liberarGps?.();
    this.mapa?.remove();
    this.mapa = null;
  }

  // ---------------------------------------------------------------- creación
  private crearMapa(): void {
    const mapa = L.map(this.lienzo().nativeElement, { zoomControl: false, attributionControl: true }).setView([-2.17, -79.92], 12);
    // Mosaicos de OpenStreetMap (sin clave; CARTO ya exige una). El filtro CSS los desatura para que lo importante (paradas, ruta) tenga color. Se guardan en el
    // caché del service worker (ngsw-config) para que las zonas ya vistas se vean sin conexión.
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '© OpenStreetMap',
    }).addTo(mapa);
    // Si la persona mueve el mapa con el dedo, la cámara deja de seguirla hasta que toque «centrar»
    mapa.on('dragstart', () => (this.seguir = false));
    mapa.on('click', () => {
      if (!this.seguimiento()) this.elegir(null);
    });
    this.mapa = mapa;
    this.dibujarParadas(this.jornada.visitas(), this.seleccion());
    const p = this.gps.posicion();
    if (p) this.alMoverme(p);
  }

  private aplicarParametros(): void {
    const id = Number(this.consulta.get('plan'));
    const visita = id ? this.jornada.visita(id) : undefined;
    if (!visita) return;
    this.elegir(visita);
    if (this.consulta.get('ir') && visita.accion) this.iniciar(visita);
  }

  // ---------------------------------------------------------------- paradas
  private dibujarParadas(visitas: Visita[], elegida: number | null): void {
    const mapa = this.mapa;
    if (!mapa) return;
    const vivos = new Set(visitas.map((v) => v.plan.planId));
    for (const [id, pin] of this.pines) {
      if (!vivos.has(id)) {
        pin.remove();
        this.pines.delete(id);
      }
    }
    visitas.forEach((v, i) => {
      const html = `<div class="pin ${elegida === v.plan.planId ? 'elegido' : ''}" style="--c:${COLORES[v.estado] ?? '#504141'}"><span>${v.estado === 'REALIZADA' ? '✓' : i + 1}</span></div>`;
      const icono = L.divIcon({ html, className: '', iconSize: [34, 34], iconAnchor: [17, 34] });
      const existente = this.pines.get(v.plan.planId);
      if (existente) {
        existente.setIcon(icono);
      } else {
        const pin = L.marker([v.plan.latitud, v.plan.longitud], { icon: icono, title: v.plan.nombre }).addTo(mapa);
        pin.on('click', (e) => {
          L.DomEvent.stopPropagation(e);
          const actual = this.jornada.visita(v.plan.planId);
          if (actual && !this.seguimiento()) this.elegir(actual);
        });
        this.pines.set(v.plan.planId, pin);
      }
    });

    // La «ruta del día»: línea punteada que une las paradas en orden
    const trazo = visitas.map((v) => [v.plan.latitud, v.plan.longitud] as L.LatLngTuple);
    if (this.capaDia) {
      this.capaDia.setLatLngs(trazo);
    } else if (trazo.length > 1) {
      this.capaDia = L.polyline(trazo, { color: '#141012', weight: 3, opacity: 0.45, dashArray: '2 9', lineCap: 'round' }).addTo(mapa);
    }
    if (!this.ajustadoInicial && trazo.length) {
      this.ajustadoInicial = true;
      mapa.fitBounds(L.latLngBounds(trazo), { padding: [60, 60], maxZoom: 16 });
    }
  }

  protected elegir(v: Visita | null): void {
    this.seleccion.set(v?.plan.planId ?? null);
    if (v && this.mapa && !this.seguimiento()) {
      this.mapa.flyTo([v.plan.latitud, v.plan.longitud], Math.max(this.mapa.getZoom(), 15), { duration: 0.6 });
    }
  }

  // ---------------------------------------------------------------- seguimiento (tipo Uber)
  protected iniciar(v: Visita): void {
    this.seleccion.set(v.plan.planId);
    this.llegaste.set(false);
    this.restante.set(null);
    this.seguir = true;
    this.seguimiento.set({ planId: v.plan.planId, ruta: null, calculando: false });
    this.gps.reintentar();
    const yo = this.gps.posicion();
    if (yo) void this.calcularRuta(yo);
    else this.avisos.ok('Buscando tu ubicación…');
  }

  protected terminar(): void {
    this.seguimiento.set(null);
    this.llegaste.set(false);
    this.restante.set(null);
    this.capaGuia?.remove();
    this.capaGuia = null;
    const trazo = this.jornada.visitas().map((v) => [v.plan.latitud, v.plan.longitud] as L.LatLngTuple);
    if (trazo.length && this.mapa) this.mapa.fitBounds(L.latLngBounds(trazo), { padding: [60, 60], maxZoom: 16 });
  }

  private async calcularRuta(yo: Punto): Promise<void> {
    const s = this.seguimiento();
    const destino = s ? this.jornada.visita(s.planId) : undefined;
    if (!s || !destino || s.calculando) return;
    this.ultimoCalculo = Date.now();
    this.seguimiento.set({ ...s, calculando: true });
    const ruta = await this.rutas.calcular(yo, { lat: destino.plan.latitud, lng: destino.plan.longitud });
    const ahora = this.seguimiento();
    if (!ahora || ahora.planId !== s.planId) return; // se canceló o se cambió de destino mientras se calculaba
    this.seguimiento.set({ ...ahora, ruta, calculando: false });
    this.restante.set(ruta.metros);
    this.dibujarGuia(ruta);
    if (this.seguir && this.mapa) {
      this.mapa.fitBounds(L.latLngBounds(ruta.puntos.map((p) => [p.lat, p.lng] as L.LatLngTuple)), { padding: [90, 70], maxZoom: 17 });
    }
  }

  private dibujarGuia(ruta: RutaCalculada): void {
    if (!this.mapa) return;
    this.capaGuia?.remove();
    const puntos = ruta.puntos.map((p) => [p.lat, p.lng] as L.LatLngTuple);
    // Dos líneas superpuestas: una blanca ancha (el «borde») y otra rubí encima. Si no hay servicio de rutas, punteada.
    this.capaGuia = L.layerGroup([
      L.polyline(puntos, { color: '#fff', weight: 11, opacity: 0.95, lineCap: 'round', lineJoin: 'round' }),
      L.polyline(puntos, { color: '#d91b24', weight: 6, lineCap: 'round', lineJoin: 'round', dashArray: ruta.porCalles ? undefined : '1 10' }),
    ]).addTo(this.mapa);
  }

  /** Llega una lectura nueva del GPS. */
  private alMoverme(p: { lat: number; lng: number; precision: number }): void {
    const mapa = this.mapa;
    if (mapa) {
      const centro: L.LatLngTuple = [p.lat, p.lng];
      if (this.pinYo) {
        this.pinYo.setLatLng(centro);
        this.circuloPrecision?.setLatLng(centro).setRadius(p.precision);
      } else {
        this.pinYo = L.marker(centro, {
          icon: L.divIcon({ html: '<div class="yo"></div>', className: '', iconSize: [18, 18] }),
          interactive: false,
          zIndexOffset: 1000,
        }).addTo(mapa);
        this.circuloPrecision = L.circle(centro, { radius: p.precision, color: '#2563eb', weight: 1, fillOpacity: 0.08, interactive: false }).addTo(mapa);
      }
    }

    const s = this.seguimiento();
    if (!s) return;
    const destino = this.jornada.visita(s.planId);
    if (!destino) return;
    const directa = distanciaMetros(p, { lat: destino.plan.latitud, lng: destino.plan.longitud });

    // Llegada: la distancia directa ya está dentro del margen. El panel pasa a «Llegaste» (el servidor la vuelve a medir al marcar).
    if (directa <= MARGEN_METROS && !this.llegaste()) {
      this.llegaste.set(true);
      navigator.vibrate?.([120, 60, 120]);
    } else if (directa > MARGEN_METROS + 40 && this.llegaste()) {
      this.llegaste.set(false); // histéresis de 40 m: el GPS «salta» y no queremos que el panel parpadee
    }

    if (s.ruta) {
      const { restante, desvio } = metrosRestantes(s.ruta.puntos, p);
      this.restante.set(Math.max(restante, directa)); // por calles nunca es menos que la línea recta
      const ahora = Date.now();
      const seSalio = desvio > DESVIO_RECALCULAR_M && ahora - this.ultimoCalculo > 15_000;
      const reintentarCalles = !s.ruta.porCalles && ahora - this.ultimoCalculo > 30_000; // volvió la red: se intenta de nuevo
      if ((seSalio || reintentarCalles) && !this.llegaste()) void this.calcularRuta(p);
    } else {
      this.restante.set(directa);
      if (!s.calculando) void this.calcularRuta(p);
    }

    if (this.seguir && mapa && !this.llegaste()) mapa.panTo([p.lat, p.lng], { animate: true, duration: 0.8 });
  }

  protected centrarEnMi(): void {
    const p = this.gps.posicion();
    if (!p || !this.mapa) {
      this.gps.reintentar();
      this.avisos.error(this.gps.estado() === 'denegado' ? 'Activa el permiso de ubicación del navegador' : 'Buscando tu ubicación…');
      return;
    }
    this.seguir = true;
    this.mapa.flyTo([p.lat, p.lng], Math.max(this.mapa.getZoom(), 16), { duration: 0.6 });
  }

  protected distanciaDirecta(v: Visita): number | null {
    const p = this.gps.posicion();
    return p ? distanciaMetros(p, { lat: v.plan.latitud, lng: v.plan.longitud }) : null;
  }

  protected marcar(v: Visita): void {
    void this.router.navigate(['/app/marcar', v.plan.planId]);
  }
}
