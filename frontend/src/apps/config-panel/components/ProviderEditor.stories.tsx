import type { Meta, StoryObj } from '@storybook/react-vite';
import { fn } from 'storybook/test';
import ProviderEditor from './ProviderEditor';

const meta = {
    title: 'ConfigPanel/ProviderEditor',
    component: ProviderEditor,
    parameters: { layout: 'fullscreen' },
    args: {
        isNew: false,
        onClose: fn(),
    },
    decorators: [
        (Story) => (
            <div className="h-[640px] w-[640px]">
                <Story />
            </div>
        ),
    ],
} satisfies Meta<typeof ProviderEditor>;

export default meta;
type Story = StoryObj<typeof meta>;

export const EditOllama: Story = {
    args: {
        entry: {
            id: 'prov-1',
            type: 'ollama',
            baseUrl: 'http://localhost:11434',
            apiKey: null,
            modelName: 'llama3.2',
            supportedComplexities: 1,
            isEnabled: true,
        },
    },
};

export const EditOllamaOnTailnet: Story = {
    args: {
        entry: {
            id: 'prov-2',
            type: 'ollama',
            baseUrl: 'http://gpu-box:11434',
            apiKey: null,
            modelName: 'llama3.2',
            supportedComplexities: 1,
            isEnabled: true,
            tailnet: 'home',
        },
    },
};

export const NewOpenRouter: Story = {
    args: {
        isNew: true,
        entry: {
            type: 'openrouter',
            baseUrl: 'https://openrouter.ai/api/v1',
            apiKey: '',
            modelName: null,
            supportedComplexities: 7,
            isEnabled: true,
        },
    },
};

export const NewDecisionModel: Story = {
    args: {
        kind: 'decisions',
        isNew: true,
        entry: {
            type: 'ollama',
            baseUrl: 'http://localhost:11434',
            apiKey: null,
            modelName: null,
            supportedComplexities: 8,
            isEnabled: true,
        },
    },
};

export const AddClaude: Story = {
    args: {
        isNew: true,
        entry: {
            type: 'anthropic',
            baseUrl: 'https://api.anthropic.com',
            apiKey: '',
            modelName: 'claude-haiku-5-5',
            supportedComplexities: 7,
            isEnabled: true,
            priority: -1,
        },
    },
};
