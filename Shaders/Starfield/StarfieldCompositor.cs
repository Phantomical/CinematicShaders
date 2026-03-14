using CinematicShaders.Core;
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CinematicShaders.Shaders.Starfield
{
    public class StarfieldCompositor : MonoBehaviour
    {
        private Camera _scaledSpaceCamera;
        private int _lastScreenWidth;
        private int _lastScreenHeight;
        private bool _initialized = false;
        private int _frameIndex = 0;

        // Cached camera params to detect FOV changes
        private float _cachedFOV;
        private float _cachedAspect;

        // Managed rendering resources
        private ComputeShader _computeShader;
        private int _computeKernel;
        private Material _compositeMaterial;
        private RenderTexture _hdrTexture;
        private ComputeBuffer _starCatalogBuffer;
        private CommandBuffer _commandBuffer;
        private int _catalogSize;
        private int _catalogHeroCount;

        void OnEnable()
        {
            Initialize();
            if (_initialized)
            {
                Camera.onPreRender += OnCameraPreRender;
            }
        }

        void OnDisable()
        {
            _initialized = false;
            Cleanup();
            Camera.onPreRender -= OnCameraPreRender;
        }

        void OnDestroy()
        {
            _initialized = false;

            if (StarfieldManager.Compositor == this)
                StarfieldManager.ClearCompositorReference();

            Cleanup();
        }

        private void Initialize()
        {
            if (!ShaderManager.IsLoaded)
            {
                Debug.Log("[StarfieldCompositor] Shaders not loaded - cannot initialize");
                return;
            }

            // Find Galaxy Camera
            _scaledSpaceCamera = null;
            GameObject camObj = GameObject.Find("GalaxyCamera");
            if (camObj != null)
            {
                _scaledSpaceCamera = camObj.GetComponent<Camera>();
            }

            if (_scaledSpaceCamera == null)
            {
                Debug.Log("[StarfieldCompositor] Galaxy Camera not found - will retry next frame");
                return;
            }

            // Create compute shader instance and find kernel
            _computeShader = Instantiate(ShaderManager.StarFieldPass1);
            _computeKernel = _computeShader.FindKernel("CSMain");

            // Create composite material
            _compositeMaterial = new Material(ShaderManager.StarFieldPass2);

            // Create HDR render texture
            _lastScreenWidth = _scaledSpaceCamera.pixelWidth;
            _lastScreenHeight = _scaledSpaceCamera.pixelHeight;
            _hdrTexture = CreateHDRTexture(_lastScreenWidth, _lastScreenHeight);

            // Build command buffer if we have a catalog
            RebuildCommandBuffer();

            // Attach to GalaxyCamera
            _scaledSpaceCamera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, _commandBuffer);

            _cachedFOV = _scaledSpaceCamera.fieldOfView;
            _cachedAspect = _scaledSpaceCamera.aspect;

            _initialized = true;

            // Ensure catalog is loaded/generated if settings indicate we should have one
            if (StarfieldSettings.EnableStarfield)
            {
                if (_catalogSize == 0)
                {
                    Debug.Log("[StarfieldCompositor] No catalog loaded, forcing reload...");
                    StarfieldSettings.InvalidateCatalogForReload();
                }
                StarfieldSettings.PushSettings();
            }

            Debug.Log("[StarfieldCompositor] Initialization complete");
        }

        private RenderTexture CreateHDRTexture(int width, int height)
        {
            RenderTextureFormat format;
            if (SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float))
                format = RenderTextureFormat.RGB111110Float;
            else
                format = RenderTextureFormat.ARGBHalf;

            var rt = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear);
            rt.enableRandomWrite = true;
            rt.filterMode = FilterMode.Bilinear;
            rt.Create();
            return rt;
        }

        private void RebuildCommandBuffer()
        {
            if (_commandBuffer != null)
            {
                if (_scaledSpaceCamera != null)
                    _scaledSpaceCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, _commandBuffer);
                _commandBuffer.Release();
            }

            _commandBuffer = new CommandBuffer();
            _commandBuffer.name = "Procedural Starfield Render";

            // Clear HDR texture
            _commandBuffer.SetRenderTarget(_hdrTexture);
            _commandBuffer.ClearRenderTarget(false, true, Color.black);

            // Dispatch compute if we have a catalog
            if (_starCatalogBuffer != null && _catalogSize > 0)
            {
                _commandBuffer.SetComputeTextureParam(_computeShader, _computeKernel, "OutputHDR", _hdrTexture);
                _commandBuffer.SetComputeBufferParam(_computeShader, _computeKernel, "StarCatalog", _starCatalogBuffer);
                int threadGroups = (_catalogSize + 63) / 64;
                _commandBuffer.DispatchCompute(_computeShader, _computeKernel, threadGroups, 1, 1);
            }

            // Pass 2: fullscreen composite
            _commandBuffer.SetGlobalTexture("_MainTex", _hdrTexture);
            _commandBuffer.DrawProcedural(Matrix4x4.identity, _compositeMaterial, 0, MeshTopology.Triangles, 3);

            // Re-attach if camera exists
            if (_scaledSpaceCamera != null && _initialized)
                _scaledSpaceCamera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, _commandBuffer);
        }

        public void UploadCatalog(StarData[] stars, int heroCount)
        {
            if (stars == null || stars.Length == 0)
            {
                Debug.LogWarning("[StarfieldCompositor] Cannot upload null or empty catalog");
                return;
            }

            // Release old buffer
            if (_starCatalogBuffer != null)
            {
                _starCatalogBuffer.Release();
                _starCatalogBuffer = null;
            }

            _catalogSize = stars.Length;
            _catalogHeroCount = heroCount;

            // Create new buffer (stride = 48 bytes = sizeof(StarDataNative))
            _starCatalogBuffer = new ComputeBuffer(_catalogSize, 48);
            _starCatalogBuffer.SetData(stars);

            // Rebuild command buffer with new dispatch count
            if (_initialized)
                RebuildCommandBuffer();

            Debug.Log($"[StarfieldCompositor] Catalog uploaded: {_catalogSize} stars ({_catalogHeroCount} heroes)");
        }

        private void Cleanup()
        {
            _initialized = false;

            if (_scaledSpaceCamera != null && _commandBuffer != null)
            {
                _scaledSpaceCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, _commandBuffer);
            }

            if (_commandBuffer != null)
            {
                _commandBuffer.Release();
                _commandBuffer = null;
            }

            if (_hdrTexture != null)
            {
                _hdrTexture.Release();
                _hdrTexture = null;
            }

            if (_starCatalogBuffer != null)
            {
                _starCatalogBuffer.Release();
                _starCatalogBuffer = null;
            }

            if (_compositeMaterial != null)
            {
                Destroy(_compositeMaterial);
                _compositeMaterial = null;
            }

            if (_computeShader != null)
            {
                Destroy(_computeShader);
                _computeShader = null;
            }
        }

        void OnCameraPreRender(Camera cam)
        {
            if (cam != _scaledSpaceCamera) return;
            if (!_initialized || _scaledSpaceCamera == null) return;
            if (_computeShader == null || _compositeMaterial == null) return;

            float verticalFOV = _scaledSpaceCamera.fieldOfView * Mathf.Deg2Rad;

            // Extract basis vectors in Surface Frame
            Vector3 surfaceRight = _scaledSpaceCamera.transform.right;
            Vector3 surfaceUp = _scaledSpaceCamera.transform.up;
            Vector3 surfaceForward = _scaledSpaceCamera.transform.forward;

            // Transform to Inertial Frame to counteract planetary rotation
            QuaternionD inverseRotation = QuaternionD.Inverse(Planetarium.Rotation);

            Vector3 right = (Vector3)(inverseRotation * (Vector3d)surfaceRight);
            Vector3 up = (Vector3)(inverseRotation * (Vector3d)surfaceUp);
            Vector3 forward = (Vector3)(inverseRotation * (Vector3d)surfaceForward);

            // Atmospheric extinction
            AtmosphericScatteringData.RawData atmoRaw;
            AtmosphericScatteringData.CalculatedData atmoCalc;
            try
            {
                atmoRaw = AtmosphericScatteringData.CaptureRawData();
                atmoCalc = AtmosphericScatteringData.Calculate(atmoRaw);
            }
            catch (Exception)
            {
                atmoRaw = new AtmosphericScatteringData.RawData { UpVector = Vector3.up };
                atmoCalc = new AtmosphericScatteringData.CalculatedData
                {
                    ExtinctionZenith = 1.0f,
                    ExtinctionHorizon = 1.0f
                };
            }

            int pixelWidth = _scaledSpaceCamera.pixelWidth;
            int pixelHeight = _scaledSpaceCamera.pixelHeight;

            // Set compute shader uniforms
            _computeShader.SetFloat("VerticalFOV", verticalFOV);
            _computeShader.SetFloat("AspectRatio", _scaledSpaceCamera.aspect);
            _computeShader.SetVector("CameraRight", right);
            _computeShader.SetVector("CameraUp", up);
            _computeShader.SetVector("CameraForward", forward);
            _computeShader.SetFloat("MinMagnitude", StarfieldSettings.MinMagnitude);
            _computeShader.SetFloat("MaxMagnitude", StarfieldSettings.MaxMagnitude);
            _computeShader.SetFloat("MagnitudeBias", StarfieldSettings.MagnitudeBias);
            _computeShader.SetInt("HeroCount", StarfieldSettings.HeroCount);
            _computeShader.SetFloat("Clustering", StarfieldSettings.Clustering);
            _computeShader.SetFloat("PopulationBias", StarfieldSettings.PopulationBias);
            _computeShader.SetFloat("MainSequenceStrength", StarfieldSettings.MainSequenceStrength);
            _computeShader.SetFloat("RedGiantFrequency", StarfieldSettings.RedGiantFrequency);
            _computeShader.SetFloat("Exposure", StarfieldSettings.Exposure);
            _computeShader.SetFloat("BlurPixels", StarfieldSettings.BlurPixels);
            _computeShader.SetFloat("GalacticFlatness", StarfieldSettings.GalacticFlatness);
            _computeShader.SetFloat("GalacticDiscFalloff", StarfieldSettings.GalacticDiscFalloff);
            _computeShader.SetFloat("BandCenterBoost", StarfieldSettings.BandCenterBoost);
            _computeShader.SetFloat("BandCoreSharpness", StarfieldSettings.BandCoreSharpness);
            _computeShader.SetVector("GalacticPlaneNormal", new Vector4(0, 1, 0, 0));
            _computeShader.SetFloat("BulgeIntensity", StarfieldSettings.BulgeIntensity);
            _computeShader.SetVector("BulgeCenterDirection", new Vector4(1, 0, 0, 0));
            _computeShader.SetFloat("BulgeWidth", StarfieldSettings.BulgeWidth);
            _computeShader.SetFloat("BulgeHeight", StarfieldSettings.BulgeHeight);
            _computeShader.SetFloat("BulgeSoftness", StarfieldSettings.BulgeSoftness);
            _computeShader.SetFloat("BulgeNoiseScale", StarfieldSettings.BulgeNoiseScale);
            _computeShader.SetFloat("BulgeNoiseStrength", StarfieldSettings.BulgeNoiseStrength);
            _computeShader.SetFloats("ScreenSize", pixelWidth, pixelHeight);
            _computeShader.SetFloats("InvScreenSize", 1.0f / pixelWidth, 1.0f / pixelHeight);
            _computeShader.SetInt("FrameIndex", _frameIndex);
            _computeShader.SetInt("CatalogSize", _catalogSize);
            _computeShader.SetFloat("RotationX", StarfieldSettings.RotationX);
            _computeShader.SetFloat("RotationY", StarfieldSettings.RotationY);
            _computeShader.SetFloat("RotationZ", StarfieldSettings.RotationZ);

            // Set material uniforms for Pass 2
            _compositeMaterial.SetVector("_ScreenSize", new Vector4(pixelWidth, pixelHeight, 0, 0));
            _compositeMaterial.SetVector("_InvScreenSize", new Vector4(1.0f / pixelWidth, 1.0f / pixelHeight, 0, 0));
            _compositeMaterial.SetFloat("_BloomThreshold", StarfieldSettings.BloomThreshold);
            _compositeMaterial.SetFloat("_BloomIntensity", StarfieldSettings.BloomIntensity);
            _compositeMaterial.SetFloat("_ExtinctionZenith", atmoCalc.ExtinctionZenith);
            _compositeMaterial.SetFloat("_ExtinctionHorizon", atmoCalc.ExtinctionHorizon);
            _compositeMaterial.SetVector("_AtmosphereUp", atmoRaw.UpVector);
            _compositeMaterial.SetInt("_EnableTonemapping", 1);

            _frameIndex = (_frameIndex + 1) & 7;
        }

        void Update()
        {
            if (!_initialized) return;

            // Handle camera destruction (scene transitions)
            if (_scaledSpaceCamera == null)
            {
                Debug.Log("[StarfieldCompositor] ScaledSpace camera lost, cleaning up...");
                Cleanup();
                return;
            }

            // Handle screen resize
            if (Screen.width != _lastScreenWidth || Screen.height != _lastScreenHeight ||
                _scaledSpaceCamera.pixelWidth != _lastScreenWidth ||
                _scaledSpaceCamera.pixelHeight != _lastScreenHeight)
            {
                _lastScreenWidth = _scaledSpaceCamera.pixelWidth;
                _lastScreenHeight = _scaledSpaceCamera.pixelHeight;

                // Recreate HDR texture at new size
                if (_hdrTexture != null)
                    _hdrTexture.Release();
                _hdrTexture = CreateHDRTexture(_lastScreenWidth, _lastScreenHeight);

                // Rebuild command buffer with new texture
                RebuildCommandBuffer();
                return;
            }

            // Handle FOV changes
            if (!Mathf.Approximately(_scaledSpaceCamera.fieldOfView, _cachedFOV) ||
                !Mathf.Approximately(_scaledSpaceCamera.aspect, _cachedAspect))
            {
                _cachedFOV = _scaledSpaceCamera.fieldOfView;
                _cachedAspect = _scaledSpaceCamera.aspect;
            }
        }

        // Called by manager when settings change
        public void InvalidateResources()
        {
            Cleanup();
            Initialize();
        }
    }
}
