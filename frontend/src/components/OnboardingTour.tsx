import React, { createContext, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { Compass, X } from 'lucide-react';
import { meApi, extractErrorMessage } from '../api/client';
import { useAuth } from '../context/AuthContext';
import {
  buildTourSteps,
  placeTourPopover,
  shouldAutoOpenTour,
  tourSessionKey,
  type TourAnchorRect,
  type TourPlacement,
  type TourTarget,
} from '../lib/tour';
import { primaryButtonClass, secondaryButtonClass } from './PanelShell';

interface TourContextValue {
  /** Opens the tour from the first step ("Turu tekrar başlat"). */
  start: () => void;
}

const NOOP: TourContextValue = { start: () => undefined };
/** Same as max-w-lg, the width of the centred dialog. */
const POPOVER_MAX_WIDTH = 512;
const SPOTLIGHT_PAD = 4;

const sameRect = (a: TourAnchorRect | null, b: TourAnchorRect | null) =>
  a === b ||
  (!!a && !!b && a.top === b.top && a.bottom === b.bottom && a.left === b.left && a.width === b.width && a.height === b.height);

/**
 * Follows the step's target on screen. Every page renders its own top bar and the menu can shift while the profile
 * loads, so the position is re-read on each animation frame while the tour is open; state changes only on a move.
 */
function useTargetRect(target: TourTarget | undefined, active: boolean): TourAnchorRect | null {
  const [rect, setRect] = useState<TourAnchorRect | null>(null);
  useLayoutEffect(() => {
    if (!active || !target) {
      setRect(null);
      return;
    }
    let frame = 0;
    const read = () => {
      const el = document.querySelector<HTMLElement>(`[data-tour="${target}"]`);
      const r = el?.getBoundingClientRect();
      const next = r ? { top: r.top, bottom: r.bottom, left: r.left, width: r.width, height: r.height } : null;
      setRect((prev) => (sameRect(prev, next) ? prev : next));
      frame = requestAnimationFrame(read);
    };
    read();
    return () => cancelAnimationFrame(frame);
  }, [target, active]);
  return rect;
}
const TourContext = createContext<TourContextValue | null>(null);

/** Outside a provider (e.g. a page rendered alone in a test) the restart action is a no-op. */
export const useTour = (): TourContextValue => useContext(TourContext) ?? NOOP;

/**
 * First-login tour. Mounted once above the routes, so its state survives navigation (every page renders its own
 * AppLayout). Opens by itself until the user ticks "Bir daha gösterme"; that choice is saved on the server. Closing
 * without the box saves nothing and only keeps the tour shut for this browser session.
 */
export const TourProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const { user, realProfile, profileLoading, refreshUser, refreshProfile } = useAuth();
  const [open, setOpen] = useState(false);
  const [index, setIndex] = useState(0);
  const [hideNext, setHideNext] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const dialogRef = useRef<HTMLDivElement>(null);

  const steps = useMemo(() => buildTourSteps(realProfile), [realProfile]);
  const profileReady = !!realProfile && !profileLoading;

  useEffect(() => {
    if (!open && shouldAutoOpenTour(user, profileReady)) {
      setIndex(0);
      setHideNext(false);
      setError(null);
      setOpen(true);
    }
    // Only a change of user or profile may open it; closing must not retrigger.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [user, profileReady]);

  useEffect(() => {
    if (open) dialogRef.current?.focus();
  }, [open, index]);

  const start = useCallback(() => {
    setIndex(0);
    setHideNext(user?.onboardingTourHidden === true);
    setError(null);
    setOpen(true);
  }, [user]);

  const close = useCallback(async () => {
    if (!user) return;
    sessionStorage.setItem(tourSessionKey(user.id), '1');
    const saved = user.onboardingTourHidden === true;
    if (hideNext !== saved) {
      setSaving(true);
      try {
        await meApi.updateOnboardingTour(hideNext);
        await refreshUser();
        await refreshProfile();
      } catch (err) {
        setError(extractErrorMessage(err, 'Tercihiniz kaydedilemedi. Lütfen tekrar deneyin.'));
        setSaving(false);
        return;
      }
      setSaving(false);
    }
    setOpen(false);
  }, [user, hideNext, refreshUser, refreshProfile]);

  const value = useMemo(() => ({ start }), [start]);
  const step = steps[Math.min(index, steps.length - 1)];
  const isLast = index >= steps.length - 1;
  const targetRect = useTargetRect(step?.target, open);
  // A hidden target (e.g. the menu on a narrow screen, or a panel not shown in the current view) falls back to the
  // centred dialog.
  const placement: TourPlacement | null =
    targetRect && typeof window !== 'undefined' ? placeTourPopover(targetRect, window.innerWidth, POPOVER_MAX_WIDTH) : null;

  return (
    <TourContext.Provider value={value}>
      {children}
      {open && user && step && (
        <div
          className={`fixed inset-0 z-[60] print:hidden ${
            placement ? '' : 'flex items-center justify-center bg-gray-900/40 p-4'
          }`}
        >
          {placement && targetRect && (
            <div
              aria-hidden="true"
              data-testid="tour-spotlight"
              className="pointer-events-none fixed rounded-xl ring-2 ring-[#F5C518]"
              style={{
                top: targetRect.top - SPOTLIGHT_PAD,
                left: targetRect.left - SPOTLIGHT_PAD,
                width: targetRect.width + 2 * SPOTLIGHT_PAD,
                height: targetRect.height + 2 * SPOTLIGHT_PAD,
                boxShadow: '0 0 0 9999px rgba(17, 24, 39, 0.4)',
              }}
            />
          )}
          <div
            ref={dialogRef}
            role="dialog"
            aria-modal="true"
            aria-labelledby="tour-title"
            tabIndex={-1}
            data-placement={placement ? 'below-target' : 'center'}
            onKeyDown={(e) => {
              if (e.key === 'Escape') void close();
            }}
            style={
              placement
                ? { top: placement.top, left: placement.left, width: placement.width }
                : undefined
            }
            className={`rounded-2xl bg-white shadow-xl border border-gray-100 focus:outline-none ${
              placement ? 'fixed' : 'w-full max-w-lg'
            }`}
          >
            {placement && (
              <span
                aria-hidden="true"
                data-testid="tour-arrow"
                className="absolute -top-[7px] h-3.5 w-3.5 rotate-45 border-l border-t border-gray-100 bg-white"
                style={{ left: placement.arrowLeft - 7 }}
              />
            )}
            <div className="flex items-start justify-between gap-3 px-6 pt-5">
              <div className="flex items-center gap-2.5">
                <Compass className="w-5 h-5 text-[#E0B10F]" aria-hidden="true" />
                <h2 id="tour-title" className="text-base font-bold text-gray-900">
                  {step.title}
                </h2>
              </div>
              <button
                type="button"
                aria-label="Turu kapat"
                disabled={saving}
                onClick={() => void close()}
                className="rounded-lg p-1 text-gray-400 hover:bg-gray-100 hover:text-gray-700"
              >
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="px-6 pt-2 pb-4">
              {step.where && <p className="mb-2 text-[11px] font-semibold text-amber-800">{step.where}</p>}
              <ul className="space-y-1.5 text-sm text-gray-700 leading-relaxed">
                {step.lines.map((line) => (
                  <li key={line}>{line}</li>
                ))}
              </ul>
              {error && (
                <p role="alert" className="mt-3 rounded-lg bg-red-50 border border-red-200 px-3 py-2 text-xs text-red-700">
                  {error}
                </p>
              )}
            </div>
            <div className="flex flex-wrap items-center justify-between gap-3 border-t border-gray-100 px-6 py-4">
              <label className="flex items-center gap-2 text-xs text-gray-700">
                <input type="checkbox" checked={hideNext} onChange={(e) => setHideNext(e.target.checked)} />
                Bir daha gösterme
              </label>
              <div className="flex items-center gap-2">
                <span className="text-[11px] text-gray-500" aria-live="polite">
                  Adım {index + 1} / {steps.length}
                </span>
                <button
                  type="button"
                  disabled={index === 0 || saving}
                  onClick={() => setIndex((i) => Math.max(0, i - 1))}
                  className={secondaryButtonClass}
                >
                  Geri
                </button>
                {isLast ? (
                  <button type="button" disabled={saving} onClick={() => void close()} className={primaryButtonClass}>
                    {saving ? 'Kaydediliyor...' : 'Bitir'}
                  </button>
                ) : (
                  <button
                    type="button"
                    onClick={() => setIndex((i) => Math.min(steps.length - 1, i + 1))}
                    className={primaryButtonClass}
                  >
                    İleri
                  </button>
                )}
              </div>
            </div>
          </div>
        </div>
      )}
    </TourContext.Provider>
  );
};
