import { Routes } from '@angular/router';
import { soloRoles } from './core/guardias';

// Cada pantalla se carga solo cuando se visita (`loadComponent` con import dinámico): el navegador no descarga
// el panel del analista si entra un mercaderista, y la primera carga pesa menos.
export const routes: Routes = [
  { path: 'instalar', loadComponent: () => import('./features/instalar/instalar').then((m) => m.Instalar) },
  { path: 'login', loadComponent: () => import('./features/login/login').then((m) => m.Login) },
  {
    path: 'panel',
    canActivate: [soloRoles('ADMIN', 'ANALISTA')],
    loadComponent: () => import('./features/panel/panel-shell').then((m) => m.PanelShell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'asignacion' },
      { path: 'asignacion', loadComponent: () => import('./features/panel/asignacion/asignacion').then((m) => m.Asignacion) },
      { path: 'locales', loadComponent: () => import('./features/panel/locales/locales').then((m) => m.Locales) },
      { path: 'revision', loadComponent: () => import('./features/panel/revision/revision').then((m) => m.Revision) },
    ],
  },
  {
    path: 'app',
    canActivate: [soloRoles('MERCADERISTA')],
    loadComponent: () => import('./features/mercaderista/shell').then((m) => m.MercaShell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'hoy' },
      { path: 'hoy', loadComponent: () => import('./features/mercaderista/hoy').then((m) => m.Hoy) },
      { path: 'mapa', loadComponent: () => import('./features/mercaderista/mapa').then((m) => m.Mapa) },
      { path: 'envios', loadComponent: () => import('./features/mercaderista/envios').then((m) => m.Envios) },
      { path: 'marcar/:planId', loadComponent: () => import('./features/mercaderista/marcar').then((m) => m.Marcar) },
    ],
  },
  { path: '**', redirectTo: 'login' },
];
