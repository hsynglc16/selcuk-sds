// src/components/OutcomeMappingStep.tsx
import React from 'react';
import { toggleQuestion, type MappingState } from '../lib/outcomeMapping';
import type { LearningOutcomeDto } from '../types';

interface Props {
  outcomes: LearningOutcomeDto[];
  mappings: MappingState;
  questionCount: number;
  onChange: (next: MappingState) => void;
}

/** Wizard step 5: outcomes come from the offering's pinned version and are read-only; only question mapping is edited. */
export const OutcomeMappingStep: React.FC<Props> = ({ outcomes, mappings, questionCount, onChange }) => {
  if (outcomes.length === 0) {
    return (
      <div className="rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-xs text-amber-900">
        Bu dersin öğrenme çıktısı tanımlı değil, bölüm başkanınıza başvurun.
      </div>
    );
  }

  return (
    <div className="space-y-4">
      {outcomes.map((o) => {
        const mapped = mappings[o.id] ?? [];
        return (
          <div key={o.id} className="border border-gray-200 rounded-xl p-4 space-y-3 bg-gray-50/40">
            <p className="text-xs text-gray-800">
              <span className="font-bold text-gray-900 mr-1.5">{o.code}</span>
              {o.description}
            </p>
            <div className="flex flex-wrap gap-1.5" role="group" aria-label={`${o.code} için sorular`}>
              {Array.from({ length: questionCount }, (_, i) => i + 1).map((qNo) => {
                const on = mapped.includes(qNo);
                return (
                  <button
                    key={qNo}
                    type="button"
                    aria-pressed={on}
                    aria-label={`${o.code} – S${qNo}`}
                    onClick={() => onChange(toggleQuestion(mappings, o.id, qNo))}
                    className={`px-2.5 py-1 rounded-lg text-[11px] font-semibold focus:outline-none focus-visible:ring-2 focus-visible:ring-[#F5C518] focus-visible:ring-offset-1 ${
                      on ? 'bg-[#F5C518] text-gray-900' : 'bg-white border border-gray-200 text-gray-500'
                    }`}
                  >
                    S{qNo}
                  </button>
                );
              })}
            </div>
          </div>
        );
      })}
    </div>
  );
};
