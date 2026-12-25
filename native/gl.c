// The OpenGL ES functions imported by web/osu.Framework/Graphics/GL.cs are provided by emscripten itself (-lGL).
// Imports are however only linked for libraries which are part of the build, so this file exists to be called "gl".

#include <emscripten/em_js.h>

// Replays what GL.cs has recorded. Entering JavaScript once per frame instead of for each of its thousands of calls saves most of what they cost.
// The numbers have to match those of GL.Command. Each is followed by its arguments, with names of objects being looked up as emscripten does.
EM_JS(void, glweb_execute, (const int *commands, int count), {
    const gl = GLctx, c = HEAP32;
    let i = commands >>> 2;
    const end = i + count;
    while (i < end) {
        switch (c[i]) {
            case 1: gl.drawElements(c[i + 1], c[i + 2], c[i + 3], c[i + 4]); i += 5; break;
            case 2: gl.drawArrays(c[i + 1], c[i + 2], c[i + 3]); i += 4; break;
            case 3: gl.bindBufferRange(c[i + 1], c[i + 2], GL.buffers[c[i + 3]], c[i + 4], c[i + 5]); i += 6; break;
            case 4: gl.scissor(c[i + 1], c[i + 2], c[i + 3], c[i + 4]); i += 5; break;
            case 5: gl.activeTexture(c[i + 1]); i += 2; break;
            case 6: gl.bindTexture(c[i + 1], GL.textures[c[i + 2]]); i += 3; break;
            case 7: gl.bindVertexArray(GL.vaos[c[i + 1]]); i += 2; break;
            case 8: {
                const program = GL.programs[c[i + 1]];
                gl.useProgram(program);
                gl.currentProgram = program;
                i += 2;
                break;
            }
            case 9: gl.blendEquationSeparate(c[i + 1], c[i + 2]); i += 3; break;
            case 10: gl.blendFuncSeparate(c[i + 1], c[i + 2], c[i + 3], c[i + 4]); i += 5; break;
            case 11: gl.enable(c[i + 1]); i += 2; break;
            case 12: gl.disable(c[i + 1]); i += 2; break;
            case 13: gl.bindFramebuffer(c[i + 1], GL.framebuffers[c[i + 2]]); i += 3; break;
            case 14: gl.viewport(c[i + 1], c[i + 2], c[i + 3], c[i + 4]); i += 5; break;
            case 15: gl.clear(c[i + 1]); i += 2; break;
            case 16: gl.clearColor(HEAPF32[i + 1], HEAPF32[i + 2], HEAPF32[i + 3], HEAPF32[i + 4]); i += 5; break;
            case 17: gl.clearDepth(HEAPF32[i + 1]); i += 2; break;
            case 18: gl.clearStencil(c[i + 1]); i += 2; break;
            case 19: gl.colorMask(!!c[i + 1], !!c[i + 2], !!c[i + 3], !!c[i + 4]); i += 5; break;
            case 20: gl.depthMask(!!c[i + 1]); i += 2; break;
            case 21: gl.depthFunc(c[i + 1]); i += 2; break;
            case 22: gl.stencilFunc(c[i + 1], c[i + 2], c[i + 3]); i += 4; break;
            case 23: gl.stencilOp(c[i + 1], c[i + 2], c[i + 3]); i += 4; break;
            case 24: gl.uniform1i(webglGetUniformLocation(c[i + 1]), c[i + 2]); i += 3; break;
            case 25: gl.texParameteri(c[i + 1], c[i + 2], c[i + 3]); i += 4; break;
            case 26: gl.bindRenderbuffer(c[i + 1], GL.renderbuffers[c[i + 2]]); i += 3; break;
            case 27: gl.renderbufferStorage(c[i + 1], c[i + 2], c[i + 3], c[i + 4]); i += 5; break;
            case 28: gl.invalidateFramebuffer(c[i + 1], [c[i + 2]]); i += 3; break;
            case 29: gl.bindBuffer(c[i + 1], GL.buffers[c[i + 2]]); i += 3; break;
            case 30: gl.bindBufferBase(c[i + 1], c[i + 2], GL.buffers[c[i + 3]]); i += 4; break;
            case 31: gl.enableVertexAttribArray(c[i + 1]); i += 2; break;
            case 32: gl.vertexAttribPointer(c[i + 1], c[i + 2], c[i + 3], !!c[i + 4], c[i + 5], c[i + 6]); i += 7; break;
            case 33: gl.vertexAttribIPointer(c[i + 1], c[i + 2], c[i + 3], c[i + 4], c[i + 5]); i += 6; break;
            case 34: gl.uniformBlockBinding(GL.programs[c[i + 1]], c[i + 2], c[i + 3]); i += 4; break;
            default: throw new Error('Unknown graphics command ' + c[i]);
        }
    }
});
