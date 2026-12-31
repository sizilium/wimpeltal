using Wimpeltal.Data;

namespace Wimpeltal.Render
{
    public interface ITextureAtlas
    {
        Texture Texture
        {
            get;
        }

        Position GetOffset(uint spriteIndex);

        // Renderers assign an offset to the same sprite on every update.
        // An atlas may return current when it already names that picture,
        // so an unchanged frame allocates nothing. Never mutates current.
        Position OffsetFor(Position current, uint spriteIndex) => GetOffset(spriteIndex);
    }

    public static class AtlasOffset
    {
        // GetOffset returns a fresh copy because some callers shift it in place
        // (e.g. TextRenderer). Reuse only the caller's own unchanged instance.
        public static Position Reuse(Position current, int x, int y) =>
            current is not null && current.X == x && current.Y == y ? current : new Position(x, y);
    }

    public interface ITextureAtlasBuilder
    {
        void AddSprite(uint spriteIndex, Sprite sprite);
        ITextureAtlas Create();
    }

    public interface ITextureAtlasBuilderFactory
    {
        ITextureAtlasBuilder Create();
        ITextureAtlasBuilder Create(Layer layer) => Create();
    }
}
