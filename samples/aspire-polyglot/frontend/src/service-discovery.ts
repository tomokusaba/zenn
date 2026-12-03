export function resolveServiceEndpoint(
  environment: NodeJS.ProcessEnv,
  resourceName: string,
): string {
  const prefixes = [
    `services__${resourceName}__https__0`,
    `services__${resourceName}__http__0`,
  ];

  for (const prefix of prefixes) {
    const value = environment[prefix];
    if (value) {
      return value;
    }
  }

  throw new Error(
    `No endpoint was injected for ${resourceName}. Add WithReference(${resourceName}) to the AppHost.`,
  );
}
