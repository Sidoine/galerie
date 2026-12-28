import { defineConfig } from "eslint/config";
import js from "@eslint/js";
import eslintReact from "@eslint-react/eslint-plugin";
import tseslint from "typescript-eslint";
import reactHooks from "eslint-plugin-react-hooks";

export default defineConfig([
  { ignores: [".expo/**"] },
  {
    files: ["**/*.ts", "**/*.tsx"],
    plugins: {
      js: js,
      ts: tseslint.plugin,
      reactHooks: reactHooks,
    },
    languageOptions: {
      parser: tseslint.parser,
      parserOptions: {
        ecmaVersion: "latest",
        ecmaFeatures: { jsx: true },
      },
    },
    extends: [
      "js/recommended",
      eslintReact.configs["recommended-typescript"],
      tseslint.configs.recommended,
      reactHooks.configs.flat["recommended-latest"],
    ],
  },
]);
