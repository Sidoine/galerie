module.exports = function (api) {
  api.cache(true);

  return {
    presets: [["expo/internal/babel-preset", { worklets: false }]],
    plugins: [
      ["mobx-react-plugin/babel", { flow: false }],
      ["react-native-worklets/plugin", { disableSourceMaps: true }],
    ],
  };
};
