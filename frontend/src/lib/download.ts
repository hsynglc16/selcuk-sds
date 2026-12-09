/**
 * Saves a downloaded blob under the given file name. The link is attached to the document and the object URL is
 * kept alive for a while, because revoking it right after click() can cancel the download in some browsers.
 */
export function saveBlob(blob: Blob, fileName: string): void {
  const url = window.URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  window.setTimeout(() => window.URL.revokeObjectURL(url), 10_000);
}
