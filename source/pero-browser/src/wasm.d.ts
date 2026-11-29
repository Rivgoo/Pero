declare module '*/wasm/dotnet.js' {
  export interface DotnetRuntimeConfig {
    readonly mainAssemblyName: string;
  }

  export interface DotnetRuntimeInstance {
    readonly getAssemblyExports: (assemblyName: string) => Promise<unknown>;
    readonly getConfig: () => DotnetRuntimeConfig;
  }

  export interface DotnetBuilder {
    readonly withDiagnosticTracing: (enabled: boolean) => DotnetBuilder;
    readonly create: () => Promise<DotnetRuntimeInstance>;
  }

  export const dotnet: DotnetBuilder;
}
