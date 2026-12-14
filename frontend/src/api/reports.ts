import { apiClient } from './client';
import { saveBlob } from '../lib/download';
import type { ReportSigner } from '../lib/reportSigners';

export interface ReportField {
  label: string;
  value: string;
}
export interface ReportTable {
  columns: string[];
  rows: string[][];
}
export interface ReportSection {
  heading: string;
  paragraphs?: string[] | null;
  fields?: ReportField[] | null;
  table?: ReportTable | null;
}
export interface ReportDocument {
  title: string;
  header: ReportField[];
  sections: ReportSection[];
  fileBaseName: string;
  /** Hand-signature lines printed at the end of the report. */
  signers?: ReportSigner[] | null;
}

export type ReportKind = 'exam' | 'term' | 'department' | 'faculty';

/** Backend URL of a report; format undefined = JSON for the printable page. */
export function reportUrl(kind: ReportKind, id: number, termId?: number): string {
  switch (kind) {
    case 'exam':
      return `/reports/exams/${id}`;
    case 'term':
      return `/reports/offerings/${id}/term`;
    case 'department':
      return `/reports/departments/${id}?termId=${termId ?? 0}`;
    case 'faculty':
      return `/reports/faculty?termId=${termId ?? id}`;
  }
}

function withFormat(url: string, format: string): string {
  return url + (url.includes('?') ? '&' : '?') + `format=${format}`;
}

export const reportsApi = {
  get: async (kind: ReportKind, id: number, termId?: number): Promise<ReportDocument> =>
    (await apiClient.get<ReportDocument>(reportUrl(kind, id, termId))).data,
  download: async (kind: ReportKind, id: number, format: 'docx' | 'xlsx', fileBaseName: string, termId?: number) => {
    const { data } = await apiClient.get(withFormat(reportUrl(kind, id, termId), format), { responseType: 'blob' });
    saveBlob(data as Blob, `${fileBaseName}.${format}`);
  },
};
