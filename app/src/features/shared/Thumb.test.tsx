import { fireEvent, render } from '@testing-library/react';
import { expect, it } from 'vitest';
import { Thumb } from './Thumb';

const item = { id: 1, thumbVersion: 1, colour: '#123456' };

it('asks for no picture until one exists, and hides one that fails', () => {
  const { container, rerender } = render(<Thumb item={{ ...item, thumbVersion: 0 }} />);
  expect(container.querySelector('img')).toBeNull();
  rerender(<Thumb item={item} />);
  const img = container.querySelector('img')!;
  fireEvent.error(img);
  expect(img.style.opacity).toBe('0');
  rerender(<Thumb item={{ ...item, thumbVersion: 2 }} />);
  expect(container.querySelector('img')!.style.opacity).toBe('');
});
