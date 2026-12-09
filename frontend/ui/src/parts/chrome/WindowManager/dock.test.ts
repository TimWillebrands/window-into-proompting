import { describe, expect, it } from 'vitest';
import {
    arrange,
    bestFit,
    type DockNode,
    type DockSplit,
    desktopLeaf,
    insertBeside,
    layoutNodes,
    moveSeam,
    neighbourOf,
    removeNode,
    resolveView,
    shownNodes,
} from './dock';

const tabs = (id: string): DockNode => ({
    kind: 'tabs',
    id,
    tabs: [id],
    active: id,
});

const split = (
    id: string,
    axis: 'row' | 'column',
    children: DockNode[],
    sizes = children.map(() => 1),
): DockSplit => ({ kind: 'split', id, axis, children, sizes });

const tree = split('root', 'row', [
    split('left', 'column', [tabs('a'), tabs('b')]),
    desktopLeaf,
    tabs('c'),
]);

const everything = (root: DockNode, hidden: string[] = []) =>
    shownNodes(root, (leaf) => !hidden.includes(leaf.id), false);

const options = {
    area: { width: 1200, height: 800 },
    gap: 6,
    tileBelow: { width: 200, height: 140 },
    seamWidth: 12,
};

describe('layout', () => {
    it('lays the trellis out in the unit square by weight', () => {
        const norm = layoutNodes(tree, everything(tree));
        expect(norm.get('a')).toEqual({
            x: 0,
            y: 0,
            width: 1 / 3,
            height: 0.5,
        });
        expect(norm.get('c')?.x).toBeCloseTo(2 / 3);
    });

    it('gives a collapsed node’s room to its neighbours', () => {
        const norm = layoutNodes(tree, everything(tree, ['a']));
        expect(norm.has('a')).toBe(false);
        expect(norm.get('b')).toEqual({ x: 0, y: 0, width: 1 / 3, height: 1 });
    });

    it('collapses a hidden Desktop unless nothing else is left', () => {
        expect(shownNodes(tree, () => true, true).has('desktop')).toBe(false);
        expect(shownNodes(tree, () => false, true).has('desktop')).toBe(true);
    });

    it('falls back to the nearest shown ancestor for a hidden view', () => {
        const shown = everything(tree, ['a']);
        expect(resolveView(tree, shown, 'a')).toBe('left');
        expect(resolveView(tree, shown, 'gone')).toBe('root');
        expect(resolveView(tree, shown, null)).toBe('root');
    });
});

describe('arrange', () => {
    it('fills the screen with the view and keeps gaps between windows', () => {
        const result = arrange(tree, everything(tree), 'root', options);
        expect(result.rects.get('a')).toEqual({
            x: 0,
            y: 0,
            width: 397,
            height: 397,
        });
        expect(result.rects.get('desktop')).toEqual({
            x: 403,
            y: 0,
            width: 394,
            height: 800,
        });
        expect(result.rects.get('c')?.x).toBe(803);
        expect(result.rects.get('c')?.width).toBe(397);
    });

    it('zooms the camera so one node fills the screen', () => {
        const result = arrange(tree, everything(tree), 'b', options);
        expect(result.rects.get('b')).toEqual({
            x: 0,
            y: 0,
            width: 1200,
            height: 800,
        });
        expect(result.inView).toEqual(new Set(['b']));
        expect(result.rects.get('a')?.y).toBeLessThan(0);
    });

    it('puts a seam on the gap between every pair of shown neighbours', () => {
        const result = arrange(tree, everything(tree), 'root', options);
        const seams = result.seams.map((seam) => [
            seam.split,
            seam.before,
            seam.after,
        ]);
        expect(seams).toEqual([
            ['root', 0, 1],
            ['root', 1, 2],
            ['left', 0, 1],
        ]);
        const first = result.seams[0];
        expect(first?.rect).toEqual({ x: 394, y: 0, width: 12, height: 800 });
    });

    it('draws what is too small to use as tiles, groups as one tile', () => {
        const deep = split('root', 'row', [
            desktopLeaf,
            split('tiny', 'column', [tabs('x'), tabs('y')], [1, 1]),
        ]);
        deep.sizes = [9, 1];
        const result = arrange(deep, everything(deep), 'root', options);
        expect(result.tiles).toEqual(new Set(['tiny']));
        expect(result.covered).toEqual(new Set(['x', 'y']));
        expect(result.seams.map((seam) => seam.split)).toEqual(['root']);
        const zoomed = arrange(deep, everything(deep), 'tiny', options);
        expect(zoomed.tiles.size).toBe(0);
        expect(zoomed.rects.get('x')).toEqual({
            x: 0,
            y: 0,
            width: 1200,
            height: 397,
        });
    });
});

describe('editing the tree', () => {
    it('shares a window’s place with a newcomer docked on its edge', () => {
        const { root, wrapped } = insertBeside(
            tree,
            'a',
            tabs('n'),
            'bottom',
            'share',
            's1',
        );
        expect(wrapped).toBeNull();
        const left = root.kind === 'split' ? root.children[0] : undefined;
        expect(left).toMatchObject({
            id: 'left',
            sizes: [0.5, 0.5, 1],
        });
    });

    it('wraps a window docked across its split', () => {
        const { root, wrapped } = insertBeside(
            tree,
            'a',
            tabs('n'),
            'left',
            'share',
            's1',
        );
        expect(wrapped).toBe('s1');
        const left = root.kind === 'split' ? root.children[0] : undefined;
        expect(left).toMatchObject({
            children: [{ id: 's1', axis: 'row' }, { id: 'b' }],
        });
    });

    it('appends to a view already split the same way with an equal share', () => {
        const { root } = insertBeside(
            tree,
            'root',
            tabs('n'),
            'left',
            'append',
            's1',
        );
        expect(root).toMatchObject({ sizes: [1, 1, 1, 1] });
        expect(root.kind === 'split' && root.children[0]?.id).toBe('n');
    });

    it('collapses and merges what removing a node leaves behind', () => {
        const { root, renames } = removeNode(tree, 'a');
        expect(renames).toEqual({ left: 'b' });
        expect(root).toMatchObject({
            id: 'root',
            children: [{ id: 'b' }, { id: 'desktop' }, { id: 'c' }],
        });
        const nested = split('root', 'row', [
            tabs('p'),
            split('mid', 'column', [
                tabs('q'),
                split('inner', 'row', [tabs('r'), tabs('s')]),
            ]),
        ]);
        const merged = removeNode(nested, 'q');
        expect(merged.renames).toEqual({ mid: 'inner', inner: 'root' });
        expect(merged.root).toMatchObject({
            children: [{ id: 'p' }, { id: 'r' }, { id: 's' }],
            sizes: [1, 0.5, 0.5],
        });
    });

    it('never leaves an empty tree', () => {
        expect(removeNode(tabs('only'), 'only').root).toEqual(desktopLeaf);
    });
});

describe('seams', () => {
    it('moves only the two nodes either side, each kept above a minimum', () => {
        const root = tree;
        expect(
            moveSeam(
                root,
                { before: 0, after: 1 },
                { before: 400, after: 400 },
                100,
                48,
            ),
        ).toEqual([1.25, 0.75, 1]);
        expect(
            moveSeam(
                root,
                { before: 0, after: 1 },
                { before: 400, after: 400 },
                -1000,
                48,
            )[0],
        ).toBeCloseTo(0.12);
    });
});

describe('neighbours and fit', () => {
    const norm = layoutNodes(tree, everything(tree));

    it('finds the space beside a node, at the same depth', () => {
        const shown = everything(tree);
        expect(neighbourOf(tree, shown, norm, 'a', 'right')).toBe('desktop');
        expect(neighbourOf(tree, shown, norm, 'a', 'bottom')).toBe('b');
        expect(neighbourOf(tree, shown, norm, 'c', 'left')).toBe('desktop');
        expect(neighbourOf(tree, shown, norm, 'desktop', 'left')).toBe('left');
        expect(neighbourOf(tree, shown, norm, 'a', 'left')).toBeUndefined();
    });

    it('fits a drawn rectangle to the node it covers best', () => {
        expect(bestFit(norm, { x: 0, y: 0.5, width: 0.3, height: 0.5 })).toBe(
            'b',
        );
        expect(bestFit(norm, { x: 0, y: 0, width: 1, height: 1 })).toBe('root');
    });
});
