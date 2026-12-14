import type { LoginCredentialResultDto } from '../types';

const formatExpiry = (iso?: string | null) =>
  iso ? new Date(iso).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' }) : '';

const csvCell = (value: string) => (/[;"\r\n]/.test(value) ? `"${value.replace(/"/g, '""')}"` : value);

/** Only the people whose password the head has to hand over (not the ones reached by e-mail). */
export const listedCredentials = (results: LoginCredentialResultDto[]) =>
  results.filter((r) => r.status === 'InList' && r.temporaryPassword);

/**
 * CSV for Turkish Excel: UTF-8 with BOM (otherwise Turkish letters break) and ";" as separator
 * (Turkish Excel treats "," as the decimal mark).
 */
export function buildCredentialsCsv(results: LoginCredentialResultDto[]): string {
  const header = ['Ad Soyad', 'E-posta', 'Tek kullanımlık şifre', 'Son geçerlilik', 'Not'];
  const rows = listedCredentials(results).map((r) => [
    r.fullName,
    r.email,
    r.temporaryPassword ?? '',
    formatExpiry(r.expiresAt),
    r.reason ?? '',
  ]);
  return '\uFEFF' + [header, ...rows].map((row) => row.map(csvCell).join(';')).join('\r\n') + '\r\n';
}

const html = (value: string) =>
  value.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');

/** Printable page (browser "PDF olarak kaydet"), the project's usual PDF route. */
export function buildCredentialsPrintHtml(results: LoginCredentialResultDto[], departmentName?: string | null): string {
  const rows = listedCredentials(results)
    .map(
      (r) =>
        `<tr><td>${html(r.fullName)}</td><td>${html(r.email)}</td><td class="pw">${html(r.temporaryPassword ?? '')}</td>` +
        `<td>${html(formatExpiry(r.expiresAt))}</td></tr>`
    )
    .join('');
  return `<!DOCTYPE html><html lang="tr"><head><meta charset="utf-8"><title>Giriş bilgileri</title>
<style>body{font-family:Arial,sans-serif;font-size:12px;margin:24px}table{border-collapse:collapse;width:100%}
th,td{border:1px solid #999;padding:6px;text-align:left}.pw{font-family:monospace;font-size:13px}</style></head><body>
<h1 style="font-size:16px">Sınav Değerlendirme Sistemi: tek kullanımlık giriş bilgileri${departmentName ? ` (${html(departmentName)})` : ''}</h1>
<p>Her şifre yalnızca bir girişte ve son geçerlilik tarihine kadar kullanılabilir. İlk girişte yeni şifre belirlenir.
Bu listeyi kişilere ilettikten sonra imha edin.</p>
<table><thead><tr><th>Ad Soyad</th><th>E-posta</th><th>Tek kullanımlık şifre</th><th>Son geçerlilik</th></tr></thead>
<tbody>${rows}</tbody></table></body></html>`;
}
