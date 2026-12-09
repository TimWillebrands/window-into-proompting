import type { ReactNode } from 'react';
import type { Rect } from '../WindowManager/dock';
import { placeStyle } from './layout';

export type TileProps = {
    rect: Rect;
    label: string;
    icon: ReactNode;
    splits?: { key: string; rect: Rect; icon: ReactNode }[];
    onSelect: () => void;
    onOpen: () => void;
};

export function DockTile({
    rect,
    label,
    icon,
    splits,
    onSelect,
    onOpen,
}: TileProps) {
    return (
        <button
            type="button"
            className="ui-desktop-tile"
            data-group={splits ? '' : undefined}
            style={placeStyle(rect)}
            aria-label={`${label}. Zoom in`}
            title={label}
            onClick={(event) => (event.detail === 0 ? onOpen() : onSelect())}
            onDoubleClick={onOpen}
        >
            {splits?.map((split) => (
                <span
                    key={split.key}
                    className="ui-desktop-tile-split"
                    aria-hidden="true"
                    style={{
                        left: split.rect.x - rect.x,
                        top: split.rect.y - rect.y,
                        width: split.rect.width,
                        height: split.rect.height,
                    }}
                >
                    {split.icon}
                </span>
            ))}
            {!splits && (
                <>
                    <span className="ui-desktop-tile-icon" aria-hidden="true">
                        {icon}
                    </span>
                    <span className="ui-desktop-tile-label">{label}</span>
                </>
            )}
        </button>
    );
}
