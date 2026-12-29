using System;
using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace TrueBinaryStarPlugin
{
    [StructLayout(LayoutKind.Sequential, Pack = 16)]
    internal struct Star2ShadowConstantsData
    {
        public float M11, M21, M31, M41;
        public float M12, M22, M32, M42;
        public float M13, M23, M33, M43;
        public float M14, M24, M34, M44;
        public float Star2ShadowEnabled;
        public float Star2ShadowBias;
        public float ParamsPad0;
        public float ParamsPad1;
        public float ToLightX;
        public float ToLightY;
        public float ToLightZ;
        public float ToLightPad;
        public float F11, F21, F31, F41, F12, F22, F32, F42;
        public float F13, F23, F33, F43, F14, F24, F34, F44;
        public float G11, G21, G31, G41, G12, G22, G32, G42;
        public float G13, G23, G33, G43, G14, G24, G34, G44;
        public float SkyStrength, SkyPad0, SkyPad1, SkyPad2;
        public float PlanetX, PlanetY, PlanetZ, PlanetR;
        public float H11, H21, H31, H41, H12, H22, H32, H42;
        public float H13, H23, H33, H43, H14, H24, H34, H44; // read by the atmosphere shader
    }

    internal static class Star2ShadowState
    {
        public const float OrthoHalfExtent = 10.0f;
        public const float OrthoDepth = 200.0f;
        public const float FarHalfExtent = 400.0f;
        public const float MidHalfExtent = 50.0f;
        public static object MidDsv, MidDsvRo, MidSrv;
        public static object HorizonDsv, HorizonDsvRo, HorizonSrv;
        public const float HorizonHalfExtent = 2000.0f;
        public static object FarDsv, FarDsvRo, FarSrv;
        public static float BuildHalfExtent; public static float BuildDepth;
        public static int BuildResolution; public static double CamX, CamY, CamZ;
        public const int ShadowSrvSlot = 30;
        public const int ShadowCbSlot = 7;

        public static bool ShadowPassActive = false;
        public static object DepthTexture;
        public static object DepthDsv;
        public static object DepthDsvRo;
        public static object DepthSrv;
        public static object ConstantBuffer;
        public static Star2ShadowConstantsData CurrentConstants;

        public static double[] LocalRows = new double[16];

        private static bool _allocAttempted, _uploadFailed;
        public static int AllocatedResolution; // 0 until all three maps exist
        private static Type _mappingType;
        private static MethodInfo _unmap;

        public static void EnsureResources()
        {
            EnsureConstantBuffer();
            if (!Plugin.Enabled) return;
            if (AllocatedResolution == 0) CreateMaps(Plugin.StartResolution);
        }

        static void CreateMaps(int size)
        {
            Type mgrType = AccessTools.TypeByName("VRage.Render11.Common.MyManagers");
            if (mgrType == null)
                return;

            object dsMgr = AccessTools.Field(mgrType, "DepthStencils")?.GetValue(null);
            if (dsMgr != null)
            {
                MethodInfo createDs = AccessTools.Method(dsMgr.GetType(), "CreateDepthStencil");
                if (createDs != null)
                {
                    DepthTexture = createDs.Invoke(dsMgr, new object[]
                    {
                        "Star2ShadowMap", size, size, false, 1, 0
                    });
                    if (DepthTexture != null)
                    {
                        Type dt = DepthTexture.GetType();
                        DepthDsv = AccessTools.Property(dt, "Dsv")?.GetValue(DepthTexture, null) ?? DepthTexture;
                        DepthDsvRo = AccessTools.Property(dt, "Dsv_ro")?.GetValue(DepthTexture, null)
                            ?? AccessTools.Property(dt, "DsvRo")?.GetValue(DepthTexture, null)
                            ?? DepthDsv;
                        DepthSrv = AccessTools.Property(dt, "SrvDepth")?.GetValue(DepthTexture, null)
                            ?? AccessTools.Property(dt, "Srv")?.GetValue(DepthTexture, null)
                            ?? DepthTexture;
                    }
                }
            }

            if (dsMgr != null)
            {
                object far = AccessTools.Method(dsMgr.GetType(), "CreateDepthStencil").Invoke(dsMgr,
                    new object[] { "Star2ShadowMapFar", size, size, false, 1, 0 });
                Type ft = far.GetType();
                FarDsv = AccessTools.Property(ft, "Dsv")?.GetValue(far, null) ?? far;
                FarDsvRo = AccessTools.Property(ft, "Dsv_ro")?.GetValue(far, null)
                    ?? AccessTools.Property(ft, "DsvRo")?.GetValue(far, null) ?? FarDsv;
                FarSrv = AccessTools.Property(ft, "SrvDepth")?.GetValue(far, null)
                    ?? AccessTools.Property(ft, "Srv")?.GetValue(far, null) ?? far;
            }

            if (dsMgr != null)
            {
                object mid = AccessTools.Method(dsMgr.GetType(), "CreateDepthStencil").Invoke(dsMgr,
                    new object[] { "Star2ShadowMapMid", size, size, false, 1, 0 });
                Type mt = mid.GetType();
                MidDsv = AccessTools.Property(mt, "Dsv")?.GetValue(mid, null) ?? mid;
                MidDsvRo = AccessTools.Property(mt, "Dsv_ro")?.GetValue(mid, null)
                    ?? AccessTools.Property(mt, "DsvRo")?.GetValue(mid, null) ?? MidDsv;
                MidSrv = AccessTools.Property(mt, "SrvDepth")?.GetValue(mid, null)
                    ?? AccessTools.Property(mt, "Srv")?.GetValue(mid, null) ?? mid;
            }
            if (dsMgr != null)
            {
                int hs = Math.Min(size, 4096);
                object hz = AccessTools.Method(dsMgr.GetType(), "CreateDepthStencil").Invoke(dsMgr,
                    new object[] { "Star2ShadowMapHorizon", hs, hs, false, 1, 0 });
                Type ht = hz.GetType();
                HorizonDsv = AccessTools.Property(ht, "Dsv")?.GetValue(hz, null) ?? hz;
                HorizonDsvRo = AccessTools.Property(ht, "Dsv_ro")?.GetValue(hz, null)
                    ?? AccessTools.Property(ht, "DsvRo")?.GetValue(hz, null) ?? HorizonDsv;
                HorizonSrv = AccessTools.Property(ht, "SrvDepth")?.GetValue(hz, null)
                    ?? AccessTools.Property(ht, "Srv")?.GetValue(hz, null) ?? hz;
            }
            if (DepthDsv != null && FarDsv != null && MidDsv != null && HorizonDsv != null) AllocatedResolution = size;
        }

        static void EnsureConstantBuffer()
        {
            if (_allocAttempted) return;
            Type mgrType = AccessTools.TypeByName("VRage.Render11.Common.MyManagers");
            if (mgrType == null) return;
            _allocAttempted = true;
            object bufMgr = AccessTools.Field(mgrType, "Buffers")?.GetValue(null);
            if (bufMgr != null)
            {
                MethodInfo createCb = AccessTools.Method(bufMgr.GetType(), "CreateConstantBuffer");
                if (createCb != null)
                {
                    Type usageEnum = createCb.GetParameters()[3].ParameterType;
                    object dynamicUsage = Enum.Parse(usageEnum, "Dynamic");
                    int byteSize = Marshal.SizeOf(typeof(Star2ShadowConstantsData));
                    ConstantBuffer = createCb.Invoke(bufMgr, new object[]
                    {
                        "Star2ShadowConstants", byteSize, null, dynamicUsage, false
                    });
                }
            }

            _mappingType = AccessTools.TypeByName("VRageRender.MyMapping");
            if (_mappingType != null)
            {
                _unmap = AccessTools.Method(_mappingType, "Unmap");
            }
        }

        public static void UploadConstants(object rc)
        {
            if (ConstantBuffer == null || rc == null)
                return;

            try
            {
                object ps = AccessTools.Property(rc.GetType(), "PixelShader")?.GetValue(rc, null);
                FieldInfo fDc = null;
                for (Type cur = ps?.GetType(); cur != null && fDc == null; cur = cur.BaseType)
                    fDc = AccessTools.Field(cur, "m_deviceContext");
                object dc = fDc?.GetValue(ps);

                PropertyInfo pBuf = null;
                BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                foreach (PropertyInfo prop in ConstantBuffer.GetType().GetProperties(all))
                {
                    if (prop.PropertyType.Name == "Buffer")
                    {
                        pBuf = prop;
                        break;
                    }
                }
                object nativeBuf = pBuf?.GetValue(ConstantBuffer, null);
                if (dc == null || nativeBuf == null) return;

                MethodInfo mapSub = null;
                foreach (MethodInfo m in dc.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (m.Name == "MapSubresource" && p.Length == 4 && p[1].ParameterType == typeof(int))
                    {
                        mapSub = m;
                        break;
                    }
                }
                if (mapSub == null)
                {
                    return;
                }

                ParameterInfo[] mp = mapSub.GetParameters();
                object writeDiscard = Enum.Parse(mp[2].ParameterType, "WriteDiscard");
                object noneFlags = Enum.Parse(mp[3].ParameterType, "None");
                object dataBox = mapSub.Invoke(dc, new object[] { nativeBuf, 0, writeDiscard, noneFlags });

                IntPtr dataPtr = (IntPtr)AccessTools.Field(dataBox.GetType(), "DataPointer").GetValue(dataBox);
                CurrentConstants.ParamsPad1 = StarLink.Packed;
                CurrentConstants.ToLightPad = Plugin.Enabled ? StarLink.Strength : 0f;
                if (!Plugin.Enabled) CurrentConstants.Star2ShadowEnabled = 0f;
                CurrentConstants.SkyStrength = Plugin.Enabled ? StarLink.SkyStrength : 0f;
                var planet = StarLink.Planet;
                CurrentConstants.PlanetX = planet[0]; CurrentConstants.PlanetY = planet[1]; CurrentConstants.PlanetZ = planet[2]; CurrentConstants.PlanetR = planet[3];
                Marshal.StructureToPtr(CurrentConstants, dataPtr, false);

                foreach (MethodInfo um in dc.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    ParameterInfo[] up = um.GetParameters();
                    if (um.Name == "UnmapSubresource" && up.Length == 2)
                    {
                        um.Invoke(dc, new object[] { nativeBuf, 0 });
                        break;
                    }
                }
            }
            catch (Exception e) { if (!_uploadFailed) { _uploadFailed = true; Paths.Error("constant upload failed: " + e); } }
            
        }

        public static void SetOrthoViewProj(float toLightX, float toLightY, float toLightZ, out float fwdX, out float fwdY, out float fwdZ)
        {
            float len = (float)Math.Sqrt(toLightX * toLightX + toLightY * toLightY + toLightZ * toLightZ);
            if (len < 0.0001f)
            {
                fwdX = 0f; fwdY = -1f; fwdZ = 0f;
                CurrentConstants.Star2ShadowEnabled = 0.0f;
                return;
            }

            fwdX = -toLightX / len;
            fwdY = -toLightY / len;
            fwdZ = -toLightZ / len;

            float upX = 0f, upY = 1f, upZ = 0f;
            if (Math.Abs(fwdY) > 0.98f)
            {
                upX = 1f; upY = 0f; upZ = 0f;
            }

            float rx = upY * fwdZ - upZ * fwdY;
            float ry = upZ * fwdX - upX * fwdZ;
            float rz = upX * fwdY - upY * fwdX;
            float rLen = (float)Math.Sqrt(rx * rx + ry * ry + rz * rz);
            rx /= rLen; ry /= rLen; rz /= rLen;

            float ux = fwdY * rz - fwdZ * ry;
            float uy = fwdZ * rx - fwdX * rz;
            float uz = fwdX * ry - fwdY * rx;

            BuildDepth = Math.Max(OrthoDepth, BuildHalfExtent * 8.0f); float halfZ = BuildDepth * 0.5f;
            float eyeX = -fwdX * halfZ;
            float eyeY = -fwdY * halfZ;
            float eyeZ = -fwdZ * halfZ;

            float sx = 1.0f / BuildHalfExtent;
            float sy = 1.0f / BuildHalfExtent;
            float sz = 1.0f / BuildDepth;

            double texel = 2.0 * BuildHalfExtent / BuildResolution;
            double ax = CamX - Math.Floor(CamX / 1024.0) * 1024.0;
            double ay = CamY - Math.Floor(CamY / 1024.0) * 1024.0;
            double az = CamZ - Math.Floor(CamZ / 1024.0) * 1024.0;
            double cr = ax * rx + ay * ry + az * rz;
            double cu = ax * ux + ay * uy + az * uz;
            float tx = (float)((cr - Math.Floor(cr / texel) * texel) / BuildHalfExtent);
            float ty = (float)((cu - Math.Floor(cu / texel) * texel) / BuildHalfExtent);
            float tz = 0.5f;

            LocalRows[0] = rx * sx;   LocalRows[1] = ux * sy;   LocalRows[2] = fwdX * sz;  LocalRows[3] = 0.0;
            LocalRows[4] = ry * sx;   LocalRows[5] = uy * sy;   LocalRows[6] = fwdY * sz;  LocalRows[7] = 0.0;
            LocalRows[8] = rz * sx;   LocalRows[9] = uz * sy;   LocalRows[10] = fwdZ * sz; LocalRows[11] = 0.0;
            LocalRows[12] = tx;       LocalRows[13] = ty;       LocalRows[14] = tz;        LocalRows[15] = 1.0;

            CurrentConstants = new Star2ShadowConstantsData
            {
                M11 = (float)LocalRows[0],  M21 = (float)LocalRows[4],  M31 = (float)LocalRows[8],  M41 = (float)LocalRows[12],
                M12 = (float)LocalRows[1],  M22 = (float)LocalRows[5],  M32 = (float)LocalRows[9],  M42 = (float)LocalRows[13],
                M13 = (float)LocalRows[2],  M23 = (float)LocalRows[6],  M33 = (float)LocalRows[10], M43 = (float)LocalRows[14],
                M14 = 0f,                   M24 = 0f,                   M34 = 0f,                   M44 = 1f,
                Star2ShadowEnabled = 1.0f,
                Star2ShadowBias = 0.005f / BuildDepth,
                ParamsPad0 = 0f,
                ParamsPad1 = 0f,
                ToLightX = -fwdX,
                ToLightY = -fwdY,
                ToLightZ = -fwdZ,
                ToLightPad = 0f
            };
        }
    }

    [HarmonyPatch]
    internal static class Star2PrepareQueriesPatch
    {
        private static Type _queryType;
        private static Type _viewportType;
        private static Type _projInfoType;
        private static Type _viewTypeEnum;
        private static FieldInfo _fDepthBuffer;
        private static FieldInfo _fDepthBufferRo;
        private static FieldInfo _fViewport;
        private static FieldInfo _fProjInfo;
        private static FieldInfo _fProjDir;
        private static FieldInfo _fProjFactor;
        private static FieldInfo _fViewType;
        private static FieldInfo _fViewIndex;
        private static bool _initialized;

        private static readonly string[] MatrixNames =
        {
            "M11", "M12", "M13", "M14",
            "M21", "M22", "M23", "M24",
            "M31", "M32", "M33", "M34",
            "M41", "M42", "M43", "M44"
        };

        static MethodBase TargetMethod()
        {
            Type csm = AccessTools.TypeByName("VRageRender.MyShadowCascades");
            return AccessTools.Method(csm, "PrepareQueries");
        }

        private static void WriteMatrixFields(object matBox, double[] rows, bool asFloat)
        {
            Type mt = matBox.GetType();
            for (int i = 0; i < 16; i++)
            {
                FieldInfo f = AccessTools.Field(mt, MatrixNames[i]);
                if (f != null)
                {
                    f.SetValue(matBox, asFloat ? (object)(float)rows[i] : rows[i]);
                }
            }
        }

        static bool _failed;
        static void Postfix(object[] __args)
        {
            if (_failed) return;
            try { AddStar2Queries(__args); }
            catch (Exception e)
            {
                _failed = true;
                Star2ShadowState.ShadowPassActive = false;
                Star2ShadowState.CurrentConstants.Star2ShadowEnabled = 0f;
                Paths.Error(e.ToString());
            }
        }

        static void AddStar2Queries(object[] __args)
        {
            if (__args == null || __args.Length < 2)
                return;

            IList queries = __args[1] as IList;
            if (queries == null)
                return;

            Star2ShadowState.EnsureResources();
            if (!Plugin.Enabled)
            {
                // Keep the chat command and star tracking alive so it can be turned back on
                float x = 0f, y = 0f, z = 0f;
                StarLink.Update(ref x, ref y, ref z);
                Star2ShadowState.ShadowPassActive = false;
                return;
            }

            if (!_initialized)
            {
                _initialized = true;
                _queryType = AccessTools.TypeByName("VRageRender.MyShadowmapQuery");
                _viewportType = AccessTools.TypeByName("VRageRender.MyViewport");
                _projInfoType = AccessTools.TypeByName("VRageRender.MyProjectionInfo");
                _viewTypeEnum = AccessTools.TypeByName("VRage.Render.Scene.MyViewType");
                if (_queryType == null || _viewTypeEnum == null)
                    return;

                _fDepthBuffer = AccessTools.Field(_queryType, "DepthBuffer");
                _fDepthBufferRo = AccessTools.Field(_queryType, "DepthBufferRo");
                _fViewport = AccessTools.Field(_queryType, "Viewport");
                _fProjInfo = AccessTools.Field(_queryType, "ProjectionInfo");
                _fProjDir = AccessTools.Field(_queryType, "ProjectionDir");
                _fProjFactor = AccessTools.Field(_queryType, "ProjectionFactor");
                _fViewType = AccessTools.Field(_queryType, "ViewType");
                _fViewIndex = AccessTools.Field(_queryType, "ViewIndex");
            }

            if (_queryType == null || Star2ShadowState.AllocatedResolution == 0)
                return;

            float toLightX = 0f, toLightY = 1f, toLightZ = 0f;
            if (queries.Count > 0 && queries[0] != null && _fProjDir != null)
            {
                object s1Dir = _fProjDir.GetValue(queries[0]);
                if (s1Dir != null)
                {
                    Type dt = s1Dir.GetType();
                    toLightX = -(float)AccessTools.Field(dt, "X").GetValue(s1Dir);
                    toLightY = -(float)AccessTools.Field(dt, "Y").GetValue(s1Dir);
                    toLightZ = -(float)AccessTools.Field(dt, "Z").GetValue(s1Dir);
                }
            }
            StarLink.Update(ref toLightX, ref toLightY, ref toLightZ);
            // Ids 19+ need the longer arrays, and only objects from a loaded world are sure to have them
            if (!ViewExpansion.Ready || !StarLink.Active)
            {
                Star2ShadowState.ShadowPassActive = false;
                return;
            }
            // MERGE CLOSE STARS
            foreach (object q in queries)
            {
                if (_fViewType.GetValue(q).ToString() != "ShadowCascade") continue;
                object d = _fProjDir.GetValue(q);
                float sx = -(float)AccessTools.Field(d.GetType(), "X").GetValue(d);
                float sy = -(float)AccessTools.Field(d.GetType(), "Y").GetValue(d);
                float sz = -(float)AccessTools.Field(d.GetType(), "Z").GetValue(d);
                double len = Math.Sqrt(toLightX * toLightX + toLightY * toLightY + toLightZ * toLightZ);
                double cos = (toLightX * sx + toLightY * sy + toLightZ * sz) / (len * Math.Sqrt(sx * sx + sy * sy + sz * sz));
                double deg = Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
                double t = Math.Max(0, Math.Min(1, (deg - 3.0) / 3.0));
                float k = (float)(t * t * (3 - 2 * t));
                toLightX = sx + (toLightX - sx) * k;
                toLightY = sy + (toLightY - sy) * k;
                toLightZ = sz + (toLightZ - sz) * k;
                break;
            }
            if (queries.Count > 0 && queries[0] != null)
            {
                object pi0 = _fProjInfo.GetValue(queries[0]);
                object c0 = AccessTools.Field(_projInfoType, "WorldCameraOffsetPosition").GetValue(pi0);
                Star2ShadowState.CamX = (double)AccessTools.Field(c0.GetType(), "X").GetValue(c0);
                Star2ShadowState.CamY = (double)AccessTools.Field(c0.GetType(), "Y").GetValue(c0);
                Star2ShadowState.CamZ = (double)AccessTools.Field(c0.GetType(), "Z").GetValue(c0);
            }
            double[] farRows = null, midRows = null, horizonRows = null;
            bool midOk = Star2ShadowState.MidDsv != null;
            for (int c = 3; c >= 0; c--) // far first, so near is left in CurrentConstants
            {
            Star2ShadowState.BuildHalfExtent = c == 3 ? Star2ShadowState.HorizonHalfExtent : c == 2 ? Star2ShadowState.MidHalfExtent : c == 1 ? Star2ShadowState.FarHalfExtent : Star2ShadowState.OrthoHalfExtent;
            Star2ShadowState.BuildResolution = c == 3 ? Math.Min(Star2ShadowState.AllocatedResolution, 4096) : Star2ShadowState.AllocatedResolution;
            Star2ShadowState.SetOrthoViewProj(toLightX, toLightY, toLightZ, out float fwdX, out float fwdY, out float fwdZ);
            if (c == 1) farRows = (double[])Star2ShadowState.LocalRows.Clone();
            if (c == 2) midRows = (double[])Star2ShadowState.LocalRows.Clone();
            if (c == 3) horizonRows = (double[])Star2ShadowState.LocalRows.Clone();

            object query = Activator.CreateInstance(_queryType);
            object templateProjInfo = null;
            object viewTypeVal = Enum.Parse(_viewTypeEnum, "ShadowProjection");

            if (queries.Count > 0 && queries[0] != null)
            {
                object template = queries[0];
                templateProjInfo = _fProjInfo?.GetValue(template);
                object templateVt = _fViewType?.GetValue(template);
                // keep ViewType = ShadowProjection so slot 3 never collides with Star 1 cascades
            }

            _fDepthBuffer?.SetValue(query, c == 3 ? Star2ShadowState.HorizonDsv : c == 2 ? Star2ShadowState.MidDsv : c == 1 ? Star2ShadowState.FarDsv : Star2ShadowState.DepthDsv);
            _fDepthBufferRo?.SetValue(query, c == 3 ? Star2ShadowState.HorizonDsvRo : c == 2 ? Star2ShadowState.MidDsvRo : c == 1 ? Star2ShadowState.FarDsvRo : Star2ShadowState.DepthDsvRo);
            if (_viewportType != null)
            {
                object vp = Activator.CreateInstance(_viewportType, (float)Star2ShadowState.BuildResolution, (float)Star2ShadowState.BuildResolution);
                _fViewport?.SetValue(query, vp);
            }

            if (_fProjDir != null)
            {
                object dirVec = Activator.CreateInstance(_fProjDir.FieldType);
                Type vt = dirVec.GetType();
                AccessTools.Field(vt, "X")?.SetValue(dirVec, fwdX);
                AccessTools.Field(vt, "Y")?.SetValue(dirVec, fwdY);
                AccessTools.Field(vt, "Z")?.SetValue(dirVec, fwdZ);
                _fProjDir.SetValue(query, dirVec);
            }

            if (_projInfoType != null && _fProjInfo != null)
            {
                object pi = Activator.CreateInstance(_projInfoType);
                FieldInfo fLocal = AccessTools.Field(_projInfoType, "LocalToProjection");
                FieldInfo fLocalExt = AccessTools.Field(_projInfoType, "LocalToProjectionExtruded");
                FieldInfo fWorld = AccessTools.Field(_projInfoType, "WorldToProjection");
                FieldInfo fProj = AccessTools.Field(_projInfoType, "Projection");
                FieldInfo fCamOff = AccessTools.Field(_projInfoType, "WorldCameraOffsetPosition");

                if (fLocal != null)
                {
                    object m = fLocal.GetValue(pi);
                    WriteMatrixFields(m, Star2ShadowState.LocalRows, false);
                    fLocal.SetValue(pi, m);
                    fLocalExt?.SetValue(pi, m);
                }
                if (fProj != null)
                {
                    object mp = fProj.GetValue(pi);
                    WriteMatrixFields(mp, Star2ShadowState.LocalRows, true);
                    fProj.SetValue(pi, mp);
                }
                if (fWorld != null)
                {
                    double[] worldRows = (double[])Star2ShadowState.LocalRows.Clone();
                    Star2ViewCull.Crop(worldRows, Star2ShadowState.BuildHalfExtent, Star2ShadowState.BuildDepth);
                    if (fCamOff != null && templateProjInfo != null)
                    {
                        object srcCam = fCamOff.GetValue(templateProjInfo);
                        if (srcCam != null)
                            fCamOff.SetValue(pi, srcCam);
                    }
                    if (fCamOff != null)
                    {
                        object cam = fCamOff.GetValue(pi);
                        double cx = (double)AccessTools.Field(cam.GetType(), "X").GetValue(cam);
                        double cy = (double)AccessTools.Field(cam.GetType(), "Y").GetValue(cam);
                        double cz = (double)AccessTools.Field(cam.GetType(), "Z").GetValue(cam);
                        worldRows[12] -= cx * worldRows[0] + cy * worldRows[4] + cz * worldRows[8];
                        worldRows[13] -= cx * worldRows[1] + cy * worldRows[5] + cz * worldRows[9];
                        worldRows[14] -= cx * worldRows[2] + cy * worldRows[6] + cz * worldRows[10];
                    }
                    object mw = fWorld.GetValue(pi);
                    WriteMatrixFields(mw, worldRows, false);
                    fWorld.SetValue(pi, mw);
                }
                FieldInfo fViewOrigin = AccessTools.Field(_projInfoType, "ViewOrigin");
                if (fViewOrigin != null)
                {
                    object vo = Activator.CreateInstance(fViewOrigin.FieldType);
                    Type vt = vo.GetType();
                    double halfZ = Star2ShadowState.BuildDepth * 0.5;
                    AccessTools.Field(vt, "X")?.SetValue(vo, -(double)fwdX * halfZ);
                    AccessTools.Field(vt, "Y")?.SetValue(vo, -(double)fwdY * halfZ);
                    AccessTools.Field(vt, "Z")?.SetValue(vo, -(double)fwdZ * halfZ);
                    fViewOrigin.SetValue(pi, vo);
                    
                }
                _fProjInfo.SetValue(query, pi);
            }

            _fProjFactor?.SetValue(query, c == 2 ? 1000f : Star2ShadowState.BuildResolution / (Star2ShadowState.BuildHalfExtent * 2.0f));
            _fViewType?.SetValue(query, viewTypeVal);
            // 4, 5, 6 become view ids 19-21, leaving all four spotlight slots free
            _fViewIndex?.SetValue(query, c == 3 ? 7 : 6 - c);

            FieldInfo fIgnored = AccessTools.Field(_queryType, "IgnoredEntities");
            if (fIgnored != null && fIgnored.GetValue(query) == null)
                fIgnored.SetValue(query, Activator.CreateInstance(fIgnored.FieldType));
            queries.Add(query);
            }
            {
                var k = Star2ShadowState.CurrentConstants;
                var r = farRows;
                k.F11 = (float)r[0]; k.F21 = (float)r[4]; k.F31 = (float)r[8];  k.F41 = (float)r[12];
                k.F12 = (float)r[1]; k.F22 = (float)r[5]; k.F32 = (float)r[9];  k.F42 = (float)r[13];
                k.F13 = (float)r[2]; k.F23 = (float)r[6]; k.F33 = (float)r[10]; k.F43 = (float)r[14];
                k.F44 = 1f;
                k.ParamsPad0 = 0.00003125f; // far bias, about 10 cm at depth 3200
                if (midRows != null)
                {
                    var m = midRows;
                    k.G11 = (float)m[0]; k.G21 = (float)m[4]; k.G31 = (float)m[8];  k.G41 = (float)m[12];
                    k.G12 = (float)m[1]; k.G22 = (float)m[5]; k.G32 = (float)m[9];  k.G42 = (float)m[13];
                    k.G13 = (float)m[2]; k.G23 = (float)m[6]; k.G33 = (float)m[10]; k.G43 = (float)m[14];
                    k.G44 = 1f;
                }
            var h = horizonRows;
                k.H11 = (float)h[0]; k.H21 = (float)h[4]; k.H31 = (float)h[8];  k.H41 = (float)h[12];
                k.H12 = (float)h[1]; k.H22 = (float)h[5]; k.H32 = (float)h[9];  k.H42 = (float)h[13];
                k.H13 = (float)h[2]; k.H23 = (float)h[6]; k.H33 = (float)h[10]; k.H43 = (float)h[14];
                k.H44 = 1f;
            Star2ShadowState.CurrentConstants = k;
            }
            Star2ShadowState.ShadowPassActive = true;
        }
    }
    [HarmonyPatch]
    internal static class Star2GatherBindPatch
    {
        private static PropertyInfo _pPixelShader;
        private static FieldInfo _fShaderStage;
        private static MethodInfo _mStageSetSrv;
        private static MethodInfo _mStageSetCb;
        private static PropertyInfo _pNativeSrv;
        private static PropertyInfo _pNativeBuf;

        static MethodBase TargetMethod()
        {
            Type lr = AccessTools.TypeByName("VRage.Render11.LightingStage.MyLightsRendering");
            MethodInfo m = AccessTools.Method(lr, "RenderDirectionalEnvironmentLight");
           
            return m;
        }

        

        static void Prefix(object[] __args)
        {
            // Let VRage's own ParallelTasks SingleDepth3 job populate Star2ShadowMap

            if (__args == null || __args.Length < 1 || __args[0] == null)
            {
                return;
            }

            object rc = __args[0];
            
            if (_pPixelShader == null)
                _pPixelShader = AccessTools.Property(rc.GetType(), "PixelShader");
            object ps = _pPixelShader?.GetValue(rc, null);
            if (ps == null)
            {
                return;
            }

            if (_fShaderStage == null)
            {
                for (Type cur = ps.GetType(); cur != null && _fShaderStage == null; cur = cur.BaseType)
                    _fShaderStage = AccessTools.Field(cur, "m_shaderStage");
            }
            object stage = _fShaderStage?.GetValue(ps);
            if (stage == null)
            {
                return;
            }

            if (_mStageSetSrv == null || _mStageSetCb == null)
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.Instance;
                foreach (MethodInfo m in stage.GetType().GetMethods(bf))
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length != 2 || p[0].ParameterType != typeof(int))
                        continue;
                    if (m.Name == "SetShaderResource" && p[1].ParameterType.Name == "ShaderResourceView")
                        _mStageSetSrv = m;
                    else if (m.Name == "SetConstantBuffer" && p[1].ParameterType.Name == "Buffer")
                        _mStageSetCb = m;
                }
            }

            object nativeSrv = null;
            if (Star2ShadowState.ShadowPassActive && Star2ShadowState.DepthSrv != null)
            {
                if (_pNativeSrv == null)
                    _pNativeSrv = AccessTools.Property(Star2ShadowState.DepthSrv.GetType(), "Srv");
                nativeSrv = _pNativeSrv?.GetValue(Star2ShadowState.DepthSrv, null);
                if (nativeSrv != null)
                    _mStageSetSrv?.Invoke(stage, new object[] { Star2ShadowState.ShadowSrvSlot, nativeSrv });
            }

            if (Star2ShadowState.ShadowPassActive && Star2ShadowState.FarSrv != null && _pNativeSrv != null)
            {
                object farSrv = _pNativeSrv.GetValue(Star2ShadowState.FarSrv, null);
                if (farSrv != null)
                    _mStageSetSrv?.Invoke(stage, new object[] { 31, farSrv });
            }

            if (Star2ShadowState.ShadowPassActive && Star2ShadowState.MidSrv != null && _pNativeSrv != null)
            {
                object midSrv = _pNativeSrv.GetValue(Star2ShadowState.MidSrv, null);
                if (midSrv != null)
                    _mStageSetSrv?.Invoke(stage, new object[] { 32, midSrv });
            }
            if (Star2ShadowState.ShadowPassActive && Star2ShadowState.HorizonSrv != null && _pNativeSrv != null)
            {
                object hzSrv = _pNativeSrv.GetValue(Star2ShadowState.HorizonSrv, null);
                if (hzSrv != null)
                    _mStageSetSrv?.Invoke(stage, new object[] { 33, hzSrv });
            }
            object nativeBuf = null;
            if (Star2ShadowState.ConstantBuffer != null)
            {
                Star2ShadowState.UploadConstants(rc);
                if (_pNativeBuf == null)
                {
                    BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    foreach (PropertyInfo prop in Star2ShadowState.ConstantBuffer.GetType().GetProperties(all))
                    {
                        if (prop.PropertyType.Name == "Buffer")
                        {
                            _pNativeBuf = prop;
                            break;
                        }
                    }
                }
                nativeBuf = _pNativeBuf?.GetValue(Star2ShadowState.ConstantBuffer, null);
                if (nativeBuf != null)
                    _mStageSetCb?.Invoke(stage, new object[] { Star2ShadowState.ShadowCbSlot, nativeBuf });
            }

        }
    }
}
