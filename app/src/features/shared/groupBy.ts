import type { GroupBy } from '@/backend';

export const GROUP_BY: { value: GroupBy; label: string }[] = [
  { value: 'day', label: 'Day' },
  { value: 'month', label: 'Month' },
  { value: 'year', label: 'Year' },
];
