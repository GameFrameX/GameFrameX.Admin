import typescriptParser from '@typescript-eslint/parser';
import typescriptPlugin from '@typescript-eslint/eslint-plugin';

export default [{
  files: ['**/*.ts'],
  languageOptions: { parser: typescriptParser, parserOptions: { ecmaVersion: 'latest', sourceType: 'module' } },
  plugins: { '@typescript-eslint': typescriptPlugin },
  rules: {
    ...typescriptPlugin.configs.recommended.rules,
    '@typescript-eslint/no-unused-vars': ['error', { argsIgnorePattern: '^_', caughtErrorsIgnorePattern: '^_' }],
  },
}, {
  files: ['**/*.e2e.ts'],
  rules: {
    'no-restricted-syntax': [
      'error',
      {
        selector: 'Property[key.name="storageState"] > ObjectExpression:has(Property[key.name="cookies"] > ArrayExpression[elements.length=0]):has(Property[key.name="origins"] > ArrayExpression[elements.length=0])',
        message: '空登录态请用 anonymous.ts 的 test 或 createAnonymousPage，避免重复配置会话。',
      },
      {
        selector: 'CallExpression[callee.property.name="waitForResponse"] CallExpression[callee.property.name="includes"][callee.object.callee.property.name="url"]',
        message: '接口响应请用 waitForApiResponse 精确匹配路径和方法，额外条件通过 matches 指定。',
      },
    ],
  },
}];
