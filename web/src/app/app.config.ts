import { ApplicationConfig, provideBrowserGlobalErrorListeners, isDevMode } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { routes } from './app.routes';
import { interceptorAuth } from './core/interceptor-auth';
import { provideServiceWorker } from '@angular/service-worker';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    // El interceptor agrega el token a cada petición y cierra la sesión si el servidor responde 401
    provideHttpClient(withInterceptors([interceptorAuth])),
    provideServiceWorker('sw-sync.js', { // sw-sync.js = ngsw-worker.js + envío en segundo plano (ver public/sw-sync.js)
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
  ],
};
