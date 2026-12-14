import React from 'react';
import { RESPONSIBLE_SIGNER_ROLE, signerName, type ReportSigner } from '../../lib/reportSigners';

interface SignatureBlockProps {
  signers?: ReportSigner[] | null;
  className?: string;
}

/**
 * Shared hand-signature area printed at the end of every report (PDF / print view): title and name of the signer,
 * a blank date line and a blank signature space. Kept on one page; with no signer a blank line is printed instead.
 */
export const SignatureBlock: React.FC<SignatureBlockProps> = ({ signers, className = '' }) => {
  const list: ReportSigner[] =
    signers && signers.length > 0 ? signers : [{ role: RESPONSIBLE_SIGNER_ROLE, title: null, fullName: '' }];

  return (
    <section
      aria-label="İmza alanı"
      data-testid="report-signature"
      className={`mt-10 pt-4 border-t border-gray-300 break-inside-avoid ${className}`}
      style={{ breakInside: 'avoid', pageBreakInside: 'avoid' }}
    >
      <div className="flex flex-wrap justify-end gap-x-12 gap-y-6">
        {list.map((s, i) => {
          const name = signerName(s);
          return (
            <div key={`${s.fullName}-${i}`} className="w-64 text-xs text-gray-900 space-y-3">
              <p className="text-[10px] font-semibold uppercase tracking-wide text-gray-500">{s.role}</p>
              {name ? (
                <p className="font-bold text-sm">{name}</p>
              ) : (
                <p className="flex items-end gap-1">
                  <span className="text-gray-500 shrink-0">Unvan, Ad Soyad:</span>
                  <span className="flex-1 border-b border-dotted border-gray-500 h-4" />
                </p>
              )}
              <p className="flex items-end gap-1">
                <span className="text-gray-500 shrink-0">Tarih:</span>
                <span className="flex-1 border-b border-dotted border-gray-500 h-4" />
              </p>
              <div>
                <span className="text-gray-500">İmza:</span>
                <div className="mt-1 h-14 border-b border-gray-500" />
              </div>
            </div>
          );
        })}
      </div>
    </section>
  );
};
