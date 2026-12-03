import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));

export default defineConfig({
  base: "/app/",
  plugins: [react()],
  resolve: {
    preserveSymlinks: true,
  },
  server: {
    port: 5295,
    strictPort: true,
    proxy: {
      "/api": "http://localhost:5296",
      "/ops-api": {
        target: "http://localhost:5174",
        rewrite: (p) => p.replace(/^\/ops-api/, ""),
      },
    },
  },
  build: {
    outDir: path.resolve(__dirname, "../../backend/src/SmartParking.Api/wwwroot/app"),
    emptyOutDir: true,
  },
});
