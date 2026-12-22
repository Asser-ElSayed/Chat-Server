import { defineRailway, project, service } from "railway/iac";
export const partial = "relay";
export default defineRailway(() => {
  const relay = service("relay", {
    source: { type: "github", repo: "Asser-ElSayed/Chat-Server", branch: "develop", checkSuites: true },
    deploy: { sleepApplication: true },
    build: { buildEnvironment: "V3", builder: "DOCKERFILE", dockerfilePath: "Dockerfile" },
    healthcheck: "/health",
    healthcheckTimeout: 180,
    replicas: { "ams": 1 },
  });

  return project("relay-chat", {
    variables: { managed: false },
    resources: [relay],
  });
});
