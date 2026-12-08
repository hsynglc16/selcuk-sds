import React, { useId } from 'react';

interface SelcukLogoProps {
  size?: number;
  className?: string;
}

/**
 * Selçuk Üniversitesi resmi dairesel amblemi (/selcuk-logo.png).
 */
export const SelcukLogo: React.FC<SelcukLogoProps> = ({ size = 40, className = '' }) => {
  const clipId = useId();

  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 120 120"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={`shrink-0 select-none ${className}`}
      role="img"
      aria-label="Selçuk Üniversitesi Logosu"
    >
      <defs>
        <clipPath id={clipId}>
          <circle cx="60" cy="60" r="55.5" />
        </clipPath>
      </defs>

      {/* Dış pürüzsüz beyaz dairesel halka */}
      <circle cx="60" cy="60" r="59.5" fill="#FFFFFF" />

      {/* Resmi Selçuk Üniversitesi amblemi */}
      <image
        href="/selcuk-logo.png"
        x="3"
        y="3"
        width="114"
        height="114"
        preserveAspectRatio="xMidYMid slice"
        clipPath={`url(#${clipId})`}
      />

      {/* İnce iç çerçeve halkası */}
      <circle
        cx="60"
        cy="60"
        r="54.2"
        stroke="#262626"
        strokeWidth="1.6"
        fill="none"
      />
    </svg>
  );
};
