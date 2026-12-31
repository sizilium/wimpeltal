/*
 * Context.cs - Render context which is capable of rotating the whole screen
 *
 * Copyright (C) 2018-2019  Robert Schneckenhaus
 *
 * This file is part of freeserf.net. freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see <http://www.gnu.org/licenses/>.
 */

using Silk.NET.OpenGL;
using System;

namespace Wimpeltal.Renderer
{
    public class Context
    {
        int width = -1;
        int height = -1;
        Matrix4 modelViewMatrix = Matrix4.Identity;
        Matrix4 unzoomedModelViewMatrix = Matrix4.Identity;
        float zoom = 0.0f;

        public Context(int width, int height)
        {
            // We need at least OpenGL 3.1 for instancing and shaders
            if (State.OpenGLVersionMajor < 3 || (State.OpenGLVersionMajor == 3 && State.OpenGLVersionMinor < 1))
                throw new Exception($"OpenGL version 3.1 is required for rendering. Your version is {State.OpenGLVersionMajor}.{State.OpenGLVersionMinor}.");

            State.Gl.ClearColor(0.0f, 0.0f, 0.0f, 1.0f);

            State.Gl.Enable(EnableCap.DepthTest);
            State.Gl.DepthFunc(DepthFunction.Lequal);

            State.Gl.Enable(EnableCap.Blend);
            State.Gl.BlendEquationSeparate(BlendEquationModeEXT.FuncAdd, BlendEquationModeEXT.FuncAdd);
            State.Gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.Zero);

            Resize(width, height);
        }

        public void Resize(int width, int height)
        {
            State.ClearMatrices();
            State.PushModelViewMatrix(Matrix4.Identity);
            State.PushUnzoomedModelViewMatrix(Matrix4.Identity);
            State.PushProjectionMatrix(Matrix4.CreateOrtho2D(0, width, 0, height, 0, 1));

            this.width = width;
            this.height = height;

            ApplyMatrix();
        }

        public float Zoom
        {
            get => zoom;
            set
            {
                if (Misc.FloatEqual(value, zoom) || value < 0.0f)
                    return;

                zoom = value;

                ApplyMatrix();
            }
        }

        void ApplyMatrix()
        {
            State.RestoreModelViewMatrix(modelViewMatrix);
            State.PopModelViewMatrix();
            State.RestoreUnzoomedModelViewMatrix(unzoomedModelViewMatrix);
            State.PopUnzoomedModelViewMatrix();

            modelViewMatrix = Matrix4.Identity;
            unzoomedModelViewMatrix = Matrix4.Identity;
            State.PushUnzoomedModelViewMatrix(unzoomedModelViewMatrix);

            if (!Misc.FloatEqual(zoom, 0.0f))
            {
                var x = 0.5f * width;
                var y = 0.5f * height;

                modelViewMatrix = Matrix4.CreateTranslationMatrix(x, y) *
                    Matrix4.CreateScalingMatrix(1.0f + zoom * 0.5f, 1.0f + zoom * 0.5f) *
                    Matrix4.CreateTranslationMatrix(-x, -y) *
                    modelViewMatrix;
            }

            State.PushModelViewMatrix(modelViewMatrix);
        }
    }
}
