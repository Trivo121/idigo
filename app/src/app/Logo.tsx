/** An original mark: overlapping frames with a found picture in front. */
export function Logo({ size = 24 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" aria-hidden>
      <rect x="2" y="6" width="14" height="14" rx="3.5" fill="var(--accent)" opacity="0.35" />
      <rect x="7" y="3" width="15" height="15" rx="4" fill="var(--accent)" />
      <circle cx="14.5" cy="10.5" r="3.6" fill="none" stroke="var(--on-accent)" strokeWidth="2" />
      <circle cx="14.5" cy="10.5" r="1" fill="var(--on-accent)" />
    </svg>
  );
}
