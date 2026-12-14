import React from 'react';
import { AlertCircle, CheckCircle2, Lightbulb, X } from 'lucide-react';
import { HelpTip } from './HelpTip';

export interface PanelTab<K extends string> {
  key: K;
  label: string;
  icon: React.ReactNode;
  /** Short tip shown above the tab's content: what to do on this screen. */
  help?: string;
}

/** Left vertical tab menu + content area (layout of the former admin page). */
export function PanelShell<K extends string>({
  title,
  description,
  help,
  tabs,
  activeTab,
  onTabChange,
  children,
}: {
  title: string;
  description?: string;
  /** (?) next to the panel title: what the panel is for. */
  help?: string;
  tabs: PanelTab<K>[];
  activeTab: K;
  onTabChange: (key: K) => void;
  children: React.ReactNode;
}) {
  const activeTip = tabs.find((t) => t.key === activeTab)?.help;
  return (
    <>
      <div className="mb-6">
        <h1 className="text-xl font-bold text-gray-900 flex items-center gap-2">
          {title}
          {help && <HelpTip text={help} />}
        </h1>
        {description && <p className="text-xs text-gray-500 mt-1">{description}</p>}
      </div>
      <div className="flex flex-col lg:flex-row gap-5 items-start">
        <aside
          role="tablist"
          aria-orientation="vertical"
          aria-label={title}
          className="w-full lg:w-60 shrink-0 bg-white rounded-2xl border border-gray-100 shadow-xs p-3 space-y-1.5"
        >
          {tabs.map((tab) => (
            <button
              key={tab.key}
              type="button"
              role="tab"
              aria-selected={activeTab === tab.key}
              onClick={() => onTabChange(tab.key)}
              className={`w-full flex items-center gap-3 px-4 py-3 rounded-xl text-xs font-semibold transition cursor-pointer ${
                activeTab === tab.key ? 'bg-[#FFD600] text-gray-900 shadow-2xs' : 'text-gray-800 hover:bg-gray-50'
              }`}
            >
              <span className="shrink-0">{tab.icon}</span>
              <span>{tab.label}</span>
            </button>
          ))}
        </aside>
        <section className="flex-1 min-w-0 w-full">
          {activeTip && (
            <p className="mb-4 flex items-start gap-2 rounded-xl border border-amber-200 bg-amber-50/60 px-3.5 py-2.5 text-xs text-gray-700 print:hidden">
              <Lightbulb className="w-4 h-4 shrink-0 text-[#E0B10F]" aria-hidden="true" />
              <span>{activeTip}</span>
            </p>
          )}
          {children}
        </section>
      </div>
    </>
  );
}

export const SectionHeader: React.FC<{
  title: string;
  description?: string;
  actions?: React.ReactNode;
  /** (?) next to the title: what to do in this section. */
  help?: string;
}> = ({ title, description, actions, help }) => (
  <div className="flex flex-wrap items-end justify-between gap-3 mb-5">
    <div>
      <h2 className="text-lg font-bold text-gray-900 flex items-center gap-2">
        {title}
        {help && <HelpTip text={help} />}
      </h2>
      {description && <p className="text-xs text-gray-500 mt-1">{description}</p>}
    </div>
    {actions}
  </div>
);

export const Card: React.FC<{ children: React.ReactNode; className?: string }> = ({ children, className = '' }) => (
  <div className={`bg-white rounded-2xl border border-gray-100 shadow-xs ${className}`}>{children}</div>
);

export const Alert: React.FC<{ kind: 'error' | 'success'; message: string | null; onClose?: () => void }> = ({
  kind,
  message,
  onClose,
}) => {
  if (!message) return null;
  const styles =
    kind === 'error'
      ? 'bg-red-50 border-red-200 text-red-700'
      : 'bg-emerald-50 border-emerald-200 text-emerald-800';
  const Icon = kind === 'error' ? AlertCircle : CheckCircle2;
  return (
    <div
      role={kind === 'error' ? 'alert' : 'status'}
      className={`mb-4 flex items-start gap-2 rounded-xl border px-4 py-3 text-xs ${styles}`}
    >
      <Icon className="w-4 h-4 shrink-0 mt-0.5" />
      <span className="flex-1">{message}</span>
      {onClose && (
        <button type="button" aria-label="Kapat" onClick={onClose} className="opacity-60 hover:opacity-100">
          <X className="w-3.5 h-3.5" />
        </button>
      )}
    </div>
  );
};

export const Modal: React.FC<{ title: string; onClose: () => void; children: React.ReactNode }> = ({
  title,
  onClose,
  children,
}) => (
  <div className="fixed inset-0 z-50 bg-black/45 flex items-center justify-center p-4">
    <div
      role="dialog"
      aria-modal="true"
      aria-label={title}
      className="bg-white rounded-2xl shadow-2xl border border-gray-100 max-w-md w-full p-6 relative max-h-[90vh] overflow-y-auto"
    >
      <button type="button" aria-label="Kapat" onClick={onClose} className="absolute top-4 right-4 text-gray-400 hover:text-gray-700">
        <X className="w-5 h-5" />
      </button>
      <h3 className="text-base font-bold text-gray-900 mb-4">{title}</h3>
      {children}
    </div>
  </div>
);

export const inputClass =
  'w-full rounded-xl border border-gray-200 px-3.5 py-2.5 text-sm focus:outline-none focus:ring-2 focus:ring-[#F5C518]';
export const labelClass = 'block text-xs font-semibold text-gray-800 mb-1.5';
export const primaryButtonClass =
  'inline-flex items-center gap-1.5 px-4 py-2.5 rounded-xl bg-[#FFD600] hover:bg-[#E0B10F] text-xs font-semibold text-gray-900 disabled:opacity-50 transition';
export const secondaryButtonClass =
  'inline-flex items-center gap-1.5 px-3 py-2 rounded-lg border border-gray-200 bg-white hover:bg-gray-50 text-xs font-semibold text-gray-700 disabled:opacity-50 transition';
export const dangerButtonClass =
  'inline-flex items-center gap-1.5 px-3 py-2 rounded-lg border border-red-200 text-xs font-semibold text-red-700 hover:bg-red-50 disabled:opacity-50 transition';
export const thClass = 'px-4 py-3 text-left text-[11px] font-semibold uppercase tracking-wide text-gray-500';
export const tdClass = 'px-4 py-3 text-xs text-gray-800 align-top';

export const Field: React.FC<{ label: string; htmlFor: string; children: React.ReactNode }> = ({
  label,
  htmlFor,
  children,
}) => (
  <div>
    <label htmlFor={htmlFor} className={labelClass}>
      {label}
    </label>
    {children}
  </div>
);
