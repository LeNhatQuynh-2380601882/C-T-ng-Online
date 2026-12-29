import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      "/api": "http://localhost:5227",
      "/avatars": "http://localhost:5227",
    },
  },
  build: {
    rollupOptions: { input: ["index.html", "demo.html"] },
  },
});
