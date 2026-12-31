import type { AddressInfo } from 'node:net';
import { createApi } from './api.ts';
import { loadConfig } from './config.ts';
import { Works } from './works.ts';

process.on('uncaughtException', (error) => {
    console.error('uncaught, restarting:', error);
    process.exit(1);
});
process.on('unhandledRejection', (error) => console.error('unhandled:', error));

const config = loadConfig();
const works = await Works.open(config);
const server = createApi(works, config.token).listen(config.port, config.bind, () => {
    console.log(`CDU up on ${config.bind}:${(server.address() as AddressInfo).port}, ${config.benches} benches`);
});

for (const signal of ['SIGTERM', 'SIGINT'] as const) {
    process.on(signal, () => {
        works.close().finally(() => process.exit(0));
    });
}
