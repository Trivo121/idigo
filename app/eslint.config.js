import hooks from 'eslint-plugin-react-hooks';
import tseslint from 'typescript-eslint';

const forbid = (files, patterns, message) => ({
  files,
  rules: {
    '@typescript-eslint/no-restricted-imports': ['error', { patterns: [{ group: patterns, message }] }],
  },
});

export default tseslint.config(
  { ignores: ['dist', 'dist-demo', 'src-tauri', 'node_modules', 'test-results', 'playwright-report'] },
  ...tseslint.configs.strict,
  { plugins: { 'react-hooks': hooks }, rules: { ...hooks.configs.recommended.rules } },
  {
    rules: {
      '@typescript-eslint/no-non-null-assertion': 'off',
      '@typescript-eslint/no-unused-vars': ['error', { argsIgnorePattern: '^_', varsIgnorePattern: '^_' }],
    },
  },
  // Folder boundaries described in docs/FRONTEND.md, section 5.
  forbid(['src/lib/**'], ['@/features/*', '@/ui/*', '@/state/*', '@tauri-apps/*'], 'lib/ holds pure logic only.'),
  forbid(['src/ui/**'], ['@/features/*', '@/backend/*', '@/state/*', '@tauri-apps/*'], 'ui/ must not know about photos or the backend.'),
  forbid(['src/features/**', 'src/state/**', 'src/app/**'], ['@tauri-apps/*', '@/backend/mock/*', '@/backend/tauri/*'], 'Use the contract in @/backend, not one implementation of it.'),
);
