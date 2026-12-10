import type { ComponentPropsWithRef, CSSProperties, ReactNode } from 'react';

export type ChatGapProps = Omit<ComponentPropsWithRef<'div'>, 'children'> & {
    kind: 'day' | 'later' | 'new' | 'space';
    label?: ReactNode;
    space?: number;
};

export function ChatGap({
    kind,
    label,
    space,
    className,
    style,
    ...rest
}: ChatGapProps) {
    return (
        <div
            role={kind === 'space' ? 'presentation' : 'separator'}
            className={className ? `ui-chat-gap ${className}` : 'ui-chat-gap'}
            data-kind={kind}
            style={
                space != null
                    ? ({
                          ...style,
                          '--ui-chat-gap': `${space}px`,
                      } as CSSProperties)
                    : style
            }
            {...rest}
        >
            {kind !== 'space' && label != null && (
                <span className="ui-chat-gap-label">{label}</span>
            )}
        </div>
    );
}
