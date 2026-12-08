import React, { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertCircle, Check, Minus, Plus, Trash2 } from 'lucide-react';
import { adminApi, extractErrorMessage } from '../api/client';
import type { OpticalFormTemplateDto } from '../types';

export const DEFAULT_SAMPLE_OPTICAL_LINE =
  '233311070FHÜSEYİN GÜLCAN                AABCDAABBBACBEDABCEDDAEBCD';

/**
 * 1-tabanlı (başlangıç ve bitiş dahil) güvenli Substring yardımcı fonksiyonu.
 */
export function sliceOneBased(line: string, startOneBased: number, endOneBased: number): string {
  if (!line || startOneBased < 1 || endOneBased < startOneBased) return '';
  const startIdx = startOneBased - 1;
  if (startIdx >= line.length) return '';
  const len = Math.min(endOneBased - startOneBased + 1, line.length - startIdx);
  return line.substring(startIdx, startIdx + len);
}

const FALLBACK_TEMPLATES: OpticalFormTemplateDto[] = [
  {
    id: 1,
    name: 'Selçuk Standart Optik Form',
    isActive: true,
    studentNoStart: 1,
    studentNoEnd: 9,
    examTypeCol: 10,
    fullNameStart: 11,
    fullNameEnd: 40,
    bookletCol: 41,
    answersStart: 42,
    questionCount: 25,
    answersEnd: 66,
  },
];

export const OpticalFormSettingsPanel: React.FC = () => {
  const queryClient = useQueryClient();

  const { data: serverTemplates } = useQuery({
    queryKey: ['admin-optical-forms'],
    queryFn: () => adminApi.listOpticalForms(),
  });

  const templates =
    serverTemplates && serverTemplates.length > 0 ? serverTemplates : FALLBACK_TEMPLATES;

  const [selectedId, setSelectedId] = useState<number | 'new'>(1);
  const [formName, setFormName] = useState<string>('Selçuk Standart Optik Form');
  const [isActive, setIsActive] = useState<boolean>(true);

  const [studentNoStart, setStudentNoStart] = useState<number>(1);
  const [studentNoEnd, setStudentNoEnd] = useState<number>(9);
  const [examTypeCol, setExamTypeCol] = useState<number>(10);
  const [fullNameStart, setFullNameStart] = useState<number>(11);
  const [fullNameEnd, setFullNameEnd] = useState<number>(40);
  const [bookletCol, setBookletCol] = useState<number>(41);
  const [answersStart, setAnswersStart] = useState<number>(42);
  const [questionCount, setQuestionCount] = useState<number>(25);

  const [sampleLine, setSampleLine] = useState<string>(DEFAULT_SAMPLE_OPTICAL_LINE);
  const [savedMsg, setSavedMsg] = useState<string | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const applyTemplateToState = (tpl: OpticalFormTemplateDto) => {
    setSelectedId(tpl.id);
    setFormName(tpl.name);
    setIsActive(tpl.isActive);
    setStudentNoStart(tpl.studentNoStart);
    setStudentNoEnd(tpl.studentNoEnd);
    setExamTypeCol(tpl.examTypeCol);
    setFullNameStart(tpl.fullNameStart);
    setFullNameEnd(tpl.fullNameEnd);
    setBookletCol(tpl.bookletCol);
    setAnswersStart(tpl.answersStart);
    setQuestionCount(tpl.questionCount);
    setErrorMsg(null);
  };

  useEffect(() => {
    if (!serverTemplates || serverTemplates.length === 0) return;
    const current =
      serverTemplates.find((t) => t.id === selectedId) ??
      serverTemplates.find((t) => t.isActive) ??
      serverTemplates[0];
    if (current) {
      applyTemplateToState(current);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [serverTemplates]);

  const handleStartNewTemplate = () => {
    setSelectedId('new');
    setFormName('Yeni Optik Form Düzeni');
    setIsActive(false);
    setStudentNoStart(1);
    setStudentNoEnd(9);
    setExamTypeCol(10);
    setFullNameStart(11);
    setFullNameEnd(40);
    setBookletCol(41);
    setAnswersStart(42);
    setQuestionCount(25);
    setErrorMsg(null);
    setSavedMsg(null);
  };

  const answersEnd = answersStart + Math.max(1, questionCount) - 1;

  const saveMutation = useMutation({
    mutationFn: async () => {
      const payload = {
        name: formName.trim() || 'Optik Form Düzeni',
        isActive,
        studentNoStart,
        studentNoEnd,
        examTypeCol,
        fullNameStart,
        fullNameEnd,
        bookletCol,
        answersStart,
        questionCount,
      };
      if (selectedId === 'new') {
        return adminApi.createOpticalForm(payload);
      }
      return adminApi.updateOpticalForm(selectedId, payload);
    },
    onSuccess: (saved) => {
      queryClient.invalidateQueries({ queryKey: ['admin-optical-forms'] });
      queryClient.invalidateQueries({ queryKey: ['admin-optical-settings'] });
      applyTemplateToState(saved);
      setErrorMsg(null);
      setSavedMsg(`"${saved.name}" şablonu başarıyla kaydedildi.`);
      setTimeout(() => setSavedMsg(null), 3500);
    },
    onError: (err) => {
      setErrorMsg(extractErrorMessage(err, 'Optik form şablonu kaydedilemedi.'));
    },
  });

  const setActiveMutation = useMutation({
    mutationFn: (id: number) => adminApi.setActiveOpticalForm(id),
    onSuccess: (activated) => {
      queryClient.invalidateQueries({ queryKey: ['admin-optical-forms'] });
      queryClient.invalidateQueries({ queryKey: ['admin-optical-settings'] });
      applyTemplateToState(activated);
      setErrorMsg(null);
      setSavedMsg(`"${activated.name}" aktif optik form olarak ayarlandı.`);
      setTimeout(() => setSavedMsg(null), 3500);
    },
    onError: (err) => {
      setErrorMsg(extractErrorMessage(err, 'Aktif form değiştirilemedi.'));
    },
  });

  const deleteMutation = useMutation({
    mutationFn: (id: number) => adminApi.deleteOpticalForm(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-optical-forms'] });
      queryClient.invalidateQueries({ queryKey: ['admin-optical-settings'] });
      setSavedMsg('Optik form şablonu silindi.');
      setTimeout(() => setSavedMsg(null), 3500);
    },
    onError: (err) => {
      setErrorMsg(extractErrorMessage(err, 'Optik form şablonu silinemedi.'));
    },
  });

  // Karakter cetveli uzunluğu
  const totalChars = sampleLine.length;
  const lineLength = Math.max(totalChars, answersEnd, 1);
  const rulerTicks = [1, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100].filter(
    (t) => t <= lineLength
  );
  const gridStyle: React.CSSProperties = {
    gridTemplateColumns: `repeat(${lineLength}, minmax(0, 1fr))`,
  };

  type FieldRegion = {
    key: string;
    label: string;
    start: number;
    end: number;
    singleCol?: boolean;
    cellClass: string;
    badgeClass: string;
    previewClass: string;
    bracketColor: string;
    textColor: string;
  };

  const regions: FieldRegion[] = [
    {
      key: 'studentNo',
      label: 'Öğrenci No',
      start: studentNoStart,
      end: studentNoEnd,
      cellClass: 'bg-blue-100/80 border-blue-300 text-blue-950',
      badgeClass: 'bg-blue-100 text-blue-800 border-blue-300',
      previewClass: 'bg-blue-100/80 border-blue-300 text-blue-950',
      bracketColor: 'border-blue-400',
      textColor: 'text-blue-700',
    },
    {
      key: 'examType',
      label: 'Sınav Türü',
      start: examTypeCol,
      end: examTypeCol,
      singleCol: true,
      cellClass: 'bg-purple-200/80 border-purple-400 text-purple-950',
      badgeClass: 'bg-purple-200 text-purple-900 border-purple-400',
      previewClass: 'bg-purple-200/80 border-purple-400 text-purple-950',
      bracketColor: 'border-purple-500',
      textColor: 'text-purple-800',
    },
    {
      key: 'fullName',
      label: 'Ad Soyad',
      start: fullNameStart,
      end: fullNameEnd,
      cellClass: 'bg-emerald-100/80 border-emerald-300 text-emerald-950',
      badgeClass: 'bg-emerald-100 text-emerald-800 border-emerald-300',
      previewClass: 'bg-emerald-100/80 border-emerald-300 text-emerald-950',
      bracketColor: 'border-emerald-400',
      textColor: 'text-emerald-700',
    },
    {
      key: 'booklet',
      label: 'Kitapçık',
      start: bookletCol,
      end: bookletCol,
      singleCol: true,
      cellClass: 'bg-amber-200/80 border-amber-400 text-amber-950',
      badgeClass: 'bg-amber-200 text-amber-900 border-amber-400',
      previewClass: 'bg-amber-200/80 border-amber-400 text-amber-950',
      bracketColor: 'border-amber-500',
      textColor: 'text-amber-800',
    },
    {
      key: 'answers',
      label: 'Cevaplar',
      start: answersStart,
      end: answersEnd,
      cellClass: 'bg-rose-100/80 border-rose-300 text-rose-950',
      badgeClass: 'bg-rose-100 text-rose-800 border-rose-300',
      previewClass: 'bg-rose-100/80 border-rose-300 text-rose-950',
      bracketColor: 'border-rose-400',
      textColor: 'text-rose-700',
    },
  ];

  const getRegionForColumn = (colOneBased: number): FieldRegion | undefined =>
    regions.find((r) => colOneBased >= r.start && colOneBased <= r.end);

  const parsedAnswersText = sliceOneBased(sampleLine, answersStart, answersEnd);
  const detectedAnswerCount = parsedAnswersText.trim().length;

  const renderStepperInput = (
    label: string,
    value: number,
    onChange: (next: number) => void,
    min = 1,
    max = 500
  ) => (
    <div>
      <label className="block text-[11px] font-semibold text-gray-500 mb-1">{label}</label>
      <div className="flex items-center rounded-xl border border-gray-200 bg-white overflow-hidden">
        <button
          type="button"
          onClick={() => onChange(Math.max(min, value - 1))}
          className="px-2.5 py-2 text-gray-600 hover:bg-gray-100 transition cursor-pointer"
          aria-label={`${label} azalt`}
        >
          <Minus className="w-3.5 h-3.5" />
        </button>
        <input
          type="number"
          min={min}
          max={max}
          value={value}
          onChange={(e) => {
            const v = Number(e.target.value);
            if (Number.isFinite(v)) onChange(Math.max(min, Math.min(max, v)));
          }}
          className="w-full text-center font-mono text-xs font-bold text-gray-900 py-2 focus:outline-none"
        />
        <button
          type="button"
          onClick={() => onChange(Math.min(max, value + 1))}
          className="px-2.5 py-2 text-gray-600 hover:bg-gray-100 transition cursor-pointer"
          aria-label={`${label} artır`}
        >
          <Plus className="w-3.5 h-3.5" />
        </button>
      </div>
    </div>
  );

  return (
    <div className="space-y-6">
      {/* 1. ÜST SEKME VE ŞABLON SEÇİCİ KARTI */}
      <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-6 space-y-5">
        <div className="flex flex-wrap items-center gap-2.5">
          <span className="text-xs font-semibold text-gray-500 mr-1">Kayıtlı formlar:</span>

          {templates.map((tpl) => {
            const isSelected = selectedId === tpl.id;
            return (
              <button
                key={tpl.id}
                type="button"
                onClick={() => applyTemplateToState(tpl)}
                className={`inline-flex items-center gap-2 px-4 py-2 rounded-full text-xs font-semibold transition cursor-pointer ${
                  isSelected
                    ? 'border-2 border-amber-500 bg-amber-50/70 text-gray-900 shadow-2xs'
                    : 'border border-gray-200 bg-gray-50/70 text-gray-700 hover:bg-gray-100'
                }`}
              >
                <span>{tpl.name}</span>
                {tpl.isActive && (
                  <span className="text-emerald-600 font-bold">• aktif</span>
                )}
              </button>
            );
          })}

          <button
            type="button"
            onClick={handleStartNewTemplate}
            className={`inline-flex items-center gap-1.5 px-4 py-2 rounded-full border border-dashed text-xs font-semibold transition cursor-pointer ${
              selectedId === 'new'
                ? 'border-amber-500 bg-amber-50/50 text-amber-900'
                : 'border-gray-300 text-gray-600 hover:border-amber-500 hover:text-gray-900'
            }`}
          >
            <Plus className="w-3.5 h-3.5" />
            <span>Yeni form düzeni</span>
          </button>
        </div>

        {savedMsg && (
          <div className="rounded-xl bg-emerald-50 border border-emerald-200 px-4 py-3 text-xs text-emerald-800 font-medium flex items-center gap-2">
            <Check className="w-4 h-4 shrink-0" />
            <span>{savedMsg}</span>
          </div>
        )}

        {errorMsg && (
          <div className="rounded-xl bg-red-50 border border-red-200 px-4 py-3 text-xs text-red-700 flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            <span>{errorMsg}</span>
          </div>
        )}

        <div className="pt-4 border-t border-gray-100 flex flex-col sm:flex-row sm:items-end justify-between gap-4">
          <div className="flex-1 max-w-md">
            <label className="block text-xs font-semibold text-gray-600 mb-1.5">Form adı</label>
            <input
              type="text"
              value={formName}
              onChange={(e) => setFormName(e.target.value)}
              placeholder="Örn: Selçuk Standart Optik Form"
              className="w-full rounded-xl border border-gray-200 bg-white px-3.5 py-2.5 text-sm font-medium text-gray-900 focus:outline-none focus:ring-2 focus:ring-amber-400"
            />
          </div>

          <div className="flex items-center gap-3">
            {isActive ? (
              <span className="inline-flex items-center gap-1.5 px-3.5 py-2.5 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-700 text-xs font-semibold">
                <span>• Aktif form</span>
              </span>
            ) : (
              selectedId !== 'new' && (
                <button
                  type="button"
                  disabled={setActiveMutation.isPending}
                  onClick={() => setActiveMutation.mutate(selectedId)}
                  className="px-3.5 py-2.5 rounded-xl border border-emerald-300 bg-emerald-50 hover:bg-emerald-100 text-emerald-800 text-xs font-semibold transition cursor-pointer"
                >
                  Aktif Yap
                </button>
              )
            )}

            {selectedId !== 'new' && templates.length > 1 && (
              <button
                type="button"
                onClick={() => deleteMutation.mutate(selectedId)}
                title="Form düzenini sil"
                className="p-2.5 rounded-xl border border-gray-200 text-gray-400 hover:text-red-600 hover:bg-red-50 transition cursor-pointer"
              >
                <Trash2 className="w-4 h-4" />
              </button>
            )}

            <button
              type="button"
              disabled={saveMutation.isPending}
              onClick={() => saveMutation.mutate()}
              className="px-6 py-2.5 rounded-xl bg-[#D96B27] hover:bg-[#C25B1C] disabled:opacity-50 text-white text-xs font-semibold shadow-2xs transition cursor-pointer"
            >
              {saveMutation.isPending ? 'Kaydediliyor...' : 'Kaydet'}
            </button>
          </div>
        </div>
      </div>

      {/* 2. CANLI ÖNİZLEME (RENKLİ KARAKTER CETVELİ) KARTI */}
      <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-6 space-y-5">
        <div className="text-center">
          <h3 className="text-base font-bold text-gray-900">Canlı önizleme</h3>
          <p className="text-xs text-gray-500 mt-1">
            Ayarları değiştirdikçe satırın hangi kısmının hangi alana düştüğü anında görünür ·{' '}
            <strong className="text-gray-700">{totalChars} karakter</strong>,{' '}
            <strong className="text-gray-700">{detectedAnswerCount} cevap</strong>.
          </p>
        </div>

        {/* Cetvel + Karakter Kutucukları + Parantez Çizgileri (Esnek 100% Grid - Yatay Kaydırma Yok) */}
        <div className="w-full pb-1">
          {/* Üst Cetvel Numaraları (1, 10, 20, 30, 40, 50, 60, 70) */}
          <div className="w-full grid items-end h-5 mb-1" style={gridStyle}>
            {rulerTicks.map((col) => (
              <div
                key={col}
                style={{ gridColumn: `${col} / ${col + 1}` }}
                className="min-w-0 text-center font-mono text-[10px] text-gray-400 select-none overflow-visible whitespace-nowrap"
              >
                {col}
              </div>
            ))}
          </div>

          {/* Orta: Renkli Karakter Şeridi */}
          <div className="w-full grid" style={gridStyle}>
            {Array.from({ length: lineLength }, (_, idx) => {
              const col = idx + 1;
              const ch = sampleLine[col - 1] ?? '';
              const region = getRegionForColumn(col);
              const cellStyle = region
                ? region.cellClass
                : 'bg-gray-50 border-gray-200 text-gray-400';

              return (
                <div
                  key={col}
                  style={{ gridColumn: `${col} / ${col + 1}` }}
                  title={`Sütun ${col}${region ? ` (${region.label})` : ''}`}
                  className={`flex-1 min-w-0 text-center font-mono text-[11px] sm:text-xs font-bold py-1.5 border-y border-r first:border-l last:border-r select-none ${cellStyle}`}
                >
                  {ch === ' ' ? '·' : ch || ' '}
                </div>
              );
            })}
          </div>

          {/* Alt: Parantez Çizgileri (Bracket Lines) ve Alan Etiketleri */}
          <div className="w-full grid mt-1.5" style={gridStyle}>
            {regions.map((reg) => {
              const clampedStart = Math.max(1, reg.start);
              const clampedEnd = Math.min(lineLength, Math.max(clampedStart, reg.end));
              if (clampedStart > lineLength) return null;

              return (
                <div
                  key={reg.key}
                  style={{
                    gridColumn: `${clampedStart} / ${clampedEnd + 1}`,
                    gridRow: 1,
                  }}
                  className="flex flex-col items-center min-w-0"
                >
                  <div
                    className={`w-full h-2 border-b-2 border-l-2 border-r-2 rounded-b-sm ${reg.bracketColor}`}
                  />
                  <span
                    className={`mt-1 text-[10px] font-bold whitespace-nowrap ${reg.textColor}`}
                  >
                    {reg.label}
                  </span>
                </div>
              );
            })}
          </div>
        </div>

        {/* Örnek Optik Satırı Yapıştırma Kutusu */}
        <div className="pt-2">
          <label className="block text-xs font-semibold text-gray-600 mb-1.5">
            Optik dosyasından bir satır yapıştırın
          </label>
          <input
            type="text"
            value={sampleLine}
            onChange={(e) => setSampleLine(e.target.value)}
            className="w-full rounded-xl border border-gray-200 bg-gray-50/70 px-3.5 py-2.5 font-mono text-xs text-gray-900 focus:outline-none focus:ring-2 focus:ring-amber-400 focus:bg-white"
          />
        </div>
      </div>

      {/* 3. ALANLAR (2 SÜTUNLU İNTERAKTİF AYAR KARTLARI) */}
      <div>
        <h3 className="text-sm font-bold text-gray-800 mb-3">Alanlar</h3>
        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
          {/* Kart 1: Öğrenci No */}
          <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-5 space-y-4">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2.5">
                <span className="w-7 h-7 rounded-lg border bg-blue-100 border-blue-300 text-blue-800 font-mono text-xs font-bold flex items-center justify-center">
                  {studentNoStart}
                </span>
                <span className="text-sm font-bold text-gray-900">Öğrenci No</span>
              </div>
              <span className="text-[11px] font-medium text-gray-400">
                {studentNoStart}–{studentNoEnd} ({Math.max(0, studentNoEnd - studentNoStart + 1)}{' '}
                sütun)
              </span>
            </div>

            <div className="grid grid-cols-2 gap-3">
              {renderStepperInput('Başlangıç', studentNoStart, setStudentNoStart)}
              {renderStepperInput('Bitiş', studentNoEnd, setStudentNoEnd)}
            </div>

            <div className="rounded-xl border border-blue-300 bg-blue-100/80 px-3 py-2 font-mono text-xs font-bold text-blue-950 truncate">
              {sliceOneBased(sampleLine, studentNoStart, studentNoEnd) || '—'}
            </div>
          </div>

          {/* Kart 2: Sınav Türü */}
          <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-5 space-y-4">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2.5">
                <span className="w-7 h-7 rounded-lg border bg-purple-200 border-purple-400 text-purple-900 font-mono text-xs font-bold flex items-center justify-center">
                  {examTypeCol}
                </span>
                <span className="text-sm font-bold text-gray-900">Sınav Türü</span>
              </div>
              <span className="text-[11px] font-medium text-gray-400">Sütun {examTypeCol}</span>
            </div>

            <div className="grid grid-cols-2 gap-3">
              {renderStepperInput('Başlangıç', examTypeCol, setExamTypeCol)}
              <div>
                <label className="block text-[11px] font-semibold text-gray-500 mb-1">Bitiş</label>
                <input
                  type="text"
                  disabled
                  value="tek sütun"
                  className="w-full rounded-xl border border-gray-200 bg-gray-100 px-3 py-2 text-center text-xs font-medium text-gray-400 cursor-not-allowed"
                />
              </div>
            </div>

            <div className="rounded-xl border border-purple-400 bg-purple-200/80 px-3 py-2 font-mono text-xs font-bold text-purple-950 truncate">
              {sliceOneBased(sampleLine, examTypeCol, examTypeCol) || '—'}
            </div>
          </div>

          {/* Kart 3: Ad Soyad */}
          <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-5 space-y-4">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2.5">
                <span className="w-7 h-7 rounded-lg border bg-emerald-100 border-emerald-300 text-emerald-800 font-mono text-xs font-bold flex items-center justify-center">
                  {fullNameStart}
                </span>
                <span className="text-sm font-bold text-gray-900">Ad Soyad</span>
              </div>
              <span className="text-[11px] font-medium text-gray-400">
                {fullNameStart}–{fullNameEnd} ({Math.max(0, fullNameEnd - fullNameStart + 1)} sütun)
              </span>
            </div>

            <div className="grid grid-cols-2 gap-3">
              {renderStepperInput('Başlangıç', fullNameStart, setFullNameStart)}
              {renderStepperInput('Bitiş', fullNameEnd, setFullNameEnd)}
            </div>

            <div className="rounded-xl border border-emerald-300 bg-emerald-100/80 px-3 py-2 font-mono text-xs font-bold text-emerald-950 truncate">
              {sliceOneBased(sampleLine, fullNameStart, fullNameEnd).trim() || '—'}
            </div>
          </div>

          {/* Kart 4: Kitapçık */}
          <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-5 space-y-4">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2.5">
                <span className="w-7 h-7 rounded-lg border bg-amber-200 border-amber-400 text-amber-900 font-mono text-xs font-bold flex items-center justify-center">
                  {bookletCol}
                </span>
                <span className="text-sm font-bold text-gray-900">Kitapçık</span>
              </div>
              <span className="text-[11px] font-medium text-gray-400">Sütun {bookletCol}</span>
            </div>

            <div className="grid grid-cols-2 gap-3">
              {renderStepperInput('Başlangıç', bookletCol, setBookletCol)}
              <div>
                <label className="block text-[11px] font-semibold text-gray-500 mb-1">Bitiş</label>
                <input
                  type="text"
                  disabled
                  value="tek sütun"
                  className="w-full rounded-xl border border-gray-200 bg-gray-100 px-3 py-2 text-center text-xs font-medium text-gray-400 cursor-not-allowed"
                />
              </div>
            </div>

            <div className="rounded-xl border border-amber-400 bg-amber-200/80 px-3 py-2 font-mono text-xs font-bold text-amber-950 truncate">
              {sliceOneBased(sampleLine, bookletCol, bookletCol) || '—'}
            </div>
          </div>

          {/* Kart 5: Cevaplar */}
          <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-5 space-y-4 md:col-span-2">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2.5">
                <span className="w-7 h-7 rounded-lg border bg-rose-100 border-rose-300 text-rose-800 font-mono text-xs font-bold flex items-center justify-center">
                  {answersStart}
                </span>
                <span className="text-sm font-bold text-gray-900">Cevaplar</span>
              </div>
              <span className="text-[11px] font-medium text-gray-400">
                {answersStart}–{answersEnd} ({questionCount} soru)
              </span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
              {renderStepperInput('Başlangıç', answersStart, setAnswersStart)}
              {renderStepperInput('Bitiş', answersEnd, (nextEnd) => {
                const nextCount = Math.max(1, nextEnd - answersStart + 1);
                setQuestionCount(nextCount);
              })}
              {renderStepperInput('Soru Sayısı', questionCount, setQuestionCount, 1, 200)}
            </div>

            <div className="rounded-xl border border-rose-300 bg-rose-100/80 px-3 py-2 font-mono text-xs font-bold text-rose-950 truncate">
              {parsedAnswersText || '—'}
            </div>
          </div>
        </div>
      </div>
    </div>
  );
};
