/// <reference types="vite/client" />

declare module '*.vb?raw' {
  const content: string;
  export default content;
}

declare module '*.vbproj?raw' {
  const content: string;
  export default content;
}

declare module '*.addin?raw' {
  const content: string;
  export default content;
}
