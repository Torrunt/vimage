using System.Collections.Generic;
using SFML.Graphics;
using SFML.System;

namespace vimage.Display
{
    public class DisplayObject : Transformable, IDrawable
    {
        private readonly List<Transformable> Children = [];
        private int DrawListIndex = 0;
        public DisplayObject? Parent = null;

        public bool Visible = true;

        public TextureInfo Texture;

        public DisplayObject()
        {
            Texture = new TextureInfo(this);
        }

        public int NumChildren
        {
            get => Children.Count;
        }

        public void AddChild(Transformable child)
        {
            Children.Add(child);
            if (child is DisplayObject displayObject)
            {
                displayObject.Parent = this;
                displayObject.OnAdded();
            }
        }

        public void AddChildAt(Transformable child, int index)
        {
            Children.Insert(index, child);
            if (child is DisplayObject displayObject)
            {
                displayObject.Parent = this;
                displayObject.OnAdded();
            }
        }

        public void RemoveChild(Transformable child)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                if (!Children[i].Equals(child))
                    continue;

                if (child is DisplayObject displayObject)
                {
                    displayObject.OnRemoved();
                    displayObject.Parent = null;
                }

                Children.RemoveAt(i);
                if (i <= DrawListIndex)
                    DrawListIndex--;
                break;
            }
        }

        public void RemoveChildAt(int index)
        {
            RemoveChild(GetChildAt(index));
        }

        public void Clear()
        {
            while (NumChildren > 0)
                RemoveChildAt(0);

            Children.Clear();
            DrawListIndex = 0;
        }

        public Transformable GetChildAt(int i)
        {
            return Children[i];
        }

        public virtual void OnAdded() { }

        public virtual void OnRemoved() { }

        public void Draw(IRenderTarget Target, RenderStates states)
        {
            states.Transform *= Transform;
            for (DrawListIndex = 0; DrawListIndex < Children.Count; DrawListIndex++)
            {
                if (Children[DrawListIndex] is DisplayObject displayObject)
                {
                    if (displayObject.Visible)
                        displayObject.Draw(Target, states);
                }
                else if (Children[DrawListIndex] is IDrawable drawable)
                    drawable.Draw(Target, states);
            }
        }

        public float X
        {
            get { return Position.X; }
            set { Position = new Vector2f(value, Position.Y); }
        }
        public float Y
        {
            get { return Position.Y; }
            set { Position = new Vector2f(Position.X, value); }
        }

        public void SetPosition(float x, float y)
        {
            Position = new Vector2f(x, y);
        }

        public void SetPosition(Vector2f pos)
        {
            Position = pos;
        }

        public void Move(float offsetX, float offsetY)
        {
            Position = new Vector2f(X + offsetX, Y + offsetY);
        }

        public void Move(Vector2f offset)
        {
            Position = new Vector2f(X + offset.X, Y + offset.Y);
        }

        public float ScaleX
        {
            get { return Scale.X; }
            set { Scale = new Vector2f(value, Scale.Y); }
        }
        public float ScaleY
        {
            get { return Scale.Y; }
            set { Scale = new Vector2f(Scale.X, value); }
        }

        public void SetScale(float scaleX, float scaleY)
        {
            Scale = new Vector2f(scaleX, scaleY);
        }

        public void SetScale(float scale)
        {
            Scale = new Vector2f(scale, scale);
        }

        public void SetScale(Vector2f scale)
        {
            Scale = scale;
        }

        public void Rotate(float amount)
        {
            if (Rotation + amount > 180)
                Rotation = Rotation + amount - 360;
            else if (Rotation + amount < -180)
                Rotation = Rotation + amount + 360;
            else
                Rotation += amount;
        }

        public Color Color
        {
            get;
            set
            {
                field = value;
                for (int i = 0; i < Children.Count; i++)
                {
                    if (Children[i] is Sprite spite)
                        spite.Color = field;
                    else if (Children[i] is DisplayObject displayObject)
                        displayObject.Color = field;
                }
            }
        } = Color.White;
    }

    public sealed class TextureInfo(DisplayObject obj)
    {
        private readonly DisplayObject Obj = obj;
        public Vector2u Size = new();

        public bool Smooth
        {
            get;
            set
            {
                field = value;
                for (int i = 0; i < Obj.NumChildren; i++)
                {
                    var child = Obj.GetChildAt(i);
                    if (child is Sprite sprite)
                        sprite.Texture.Smooth = field;
                    else if (child is DisplayObject displayObject)
                        displayObject.Texture.Smooth = field;
                }
            }
        } = true;

        public bool Mipmap
        {
            get;
            set
            {
                field = value;
                if (!field)
                    return;

                for (int i = 0; i < Obj.NumChildren; i++)
                {
                    var child = Obj.GetChildAt(i);
                    if (child is Sprite sprite)
                        sprite.Texture.GenerateMipmap();
                    else if (child is DisplayObject displayObject)
                        displayObject.Texture.Mipmap = true;
                }
            }
        } = true;
    }
}
